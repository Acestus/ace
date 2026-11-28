#!/usr/bin/env python3
"""Capture Nextcloud on Violet and send the archive directly to Azure."""

import argparse
import fcntl
import hashlib
import json
import logging
import os
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

from azure.core.exceptions import ResourceExistsError
from azure.identity import CertificateCredential
from azure.storage.blob import BlobServiceClient, ContentSettings, StandardBlobTier

CONFIG = Path("/etc/nextcloud-azure-backup/azure.json")
STAGING = Path("/var/lib/ace-nextcloud-backup")
HELPER = "/usr/local/sbin/ace-nextcloud-backup"


def archive_snapshot(container, snapshot):
    length = snapshot.stat().st_size
    if length == 0:
        raise RuntimeError("Nextcloud produced an empty snapshot.")

    with snapshot.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
        stream.seek(0)
        blob = container.get_blob_client(f"backups/{digest}.tar.gz")
        try:
            blob.upload_blob(
                stream,
                length=length,
                overwrite=False,
                standard_blob_tier=StandardBlobTier.ARCHIVE,
                content_settings=ContentSettings(content_type="application/gzip"),
                metadata={"backup_sha256": digest},
                validate_content=True,
            )
        except ResourceExistsError:
            # A previous upload may have committed the same snapshot.
            pass

    stored = blob.get_blob_properties()
    if (stored.blob_tier != StandardBlobTier.ARCHIVE.value
            or stored.size != length or stored.metadata.get("backup_sha256") != digest):
        raise RuntimeError(f"Archive tier, size, or digest metadata did not match for {blob.blob_name}.")
    logging.info("Verified Azure Archive blob %s/%s (%d bytes)", container.container_name, blob.blob_name, length)


def run_backup(check_only):
    config = json.loads(CONFIG.read_text())
    with CertificateCredential(
        tenant_id=config["tenant_id"],
        client_id=config["client_id"],
        certificate_path=config["certificate_path"],
    ) as credential, BlobServiceClient(
        account_url=f"https://{config['storage_account']}.blob.core.windows.net",
        credential=credential,
        retry_total=5,
    ) as service:
        container = service.get_container_client(config["container"])
        container.get_container_properties()
        if check_only:
            subprocess.run([HELPER, "status"], check=True, stdin=subprocess.DEVNULL)
            logging.info("Nextcloud helper and Azure container are reachable.")
            return

        with TemporaryDirectory(prefix="snapshot-", dir=STAGING) as directory:
            snapshot = Path(directory) / "nextcloud.tar.gz"
            logging.info("Capturing Nextcloud on Violet")
            with snapshot.open("wb") as output:
                subprocess.run([HELPER, "snapshot"], check=True, stdout=output, stdin=subprocess.DEVNULL)
            logging.info("Snapshot complete. Uploading to Azure Archive")
            archive_snapshot(container, snapshot)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Check Nextcloud and Azure without taking a snapshot.")
    args = parser.parse_args()
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    logging.getLogger("azure").setLevel(logging.WARNING)
    if os.geteuid() != 0:
        parser.error("Run this backup as root on Violet.")
    os.umask(0o077)
    try:
        with (STAGING / "backup.lock").open("a") as lock:
            try:
                fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError:
                logging.info("A Violet backup is already running.")
                return 0
            run_backup(args.check)
    except Exception as error:
        logging.error("Backup failed (%s): %s", type(error).__name__, error)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
