# Violet Nextcloud and Azure Archive backups

Run the examples from the repository root with .NET 11. Set `ACE_BACKUP_STORAGE_ACCOUNT` to the account name in your local `.env` or shell. The CLI uses the existing private `media01` and `nextcloud` containers. The backup identity needs Blob Data Contributor on each container. The account must support the Archive access tier.

## Azure authentication

- `ACE_BACKUP_AUTH=managed-identity` is the default. Set `ACE_BACKUP_IDENTITY_RESOURCE_ID` to the full resource ID of the user-assigned identity and attach it to the Azure compute that runs the uploader. Run `backup nextcloud` there if it can reach Violet over SSH. For an SD card on the Mac, run `backup snapshot-sd` on the Mac, transfer the archive to the uploader over trusted SSH, and run `backup upload mac-sd <snapshot>` there.
- `ACE_BACKUP_AUTH=workload-identity` runs directly on a host with a trusted OIDC issuer. Configure a federated identity credential on the same user-assigned identity and set `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_FEDERATED_TOKEN_FILE` on the runner. The runner must refresh the projected token with the audience `api://AzureADTokenExchange`.
- `ACE_BACKUP_AUTH=azure-cli` uses the active `az login` session for interactive operation. It needs the same container access. Both the Mac mini and an ordinary Linux host can use this mode. Azure Arc-enabled servers expose their own system-assigned identity. Direct use of a user-assigned identity requires a supported Azure host or workload federation.

## Install the Violet helper

Violet runs a native Nextcloud install at `/var/www/nextcloud` with MariaDB. Run these commands on Violet as an administrator from the repository root. The helper reads `DATA_PATH` and `DB_AUTH_FILE` from the existing root-owned `/etc/nextcloud-azure-backup/config`. Keep the config and MariaDB client option file readable only by root.

```sh
sudo install -o root -g root -m 0755 scripts/backup/ace-nextcloud-backup /usr/local/sbin/ace-nextcloud-backup
sudo visudo -f /etc/sudoers.d/ace-nextcloud-backup
```

Use this entry when `scout` is the designated operator. The snapshot operation allows the account to read the complete Nextcloud archive, including the database, private files, and configuration. Grant maintenance operations to accounts authorized to take Nextcloud offline.

```sudoers
scout ALL=(root) NOPASSWD: /usr/local/sbin/ace-nextcloud-backup status, /usr/local/sbin/ace-nextcloud-backup snapshot
scout ALL=(root) NOPASSWD: /usr/local/sbin/ace-nextcloud-backup maintenance-on, /usr/local/sbin/ace-nextcloud-backup maintenance-off
```

```sh
dotnet run --project src/Ace.Tools.Cli -- nextcloud status
dotnet run --project src/Ace.Tools.Cli -- nextcloud maintenance on
dotnet run --project src/Ace.Tools.Cli -- nextcloud maintenance off
dotnet run --project src/Ace.Tools.Cli -- nextcloud snapshot /secure/staging/nextcloud.tar.gz
```

The CLI uses the `violet` SSH alias and trusted host key. Set `ACE_NEXTCLOUD_SSH` to a configured SSH destination if needed. Use `nextcloud --local` when running on Violet. The helper takes the same lock as the existing backup job, checks the configured data directory against Nextcloud, and preserves the previous maintenance state. The tarball includes a MariaDB dump, the Nextcloud installation and data directories, and version information. The helper releases maintenance mode after capture. The Azure upload then runs from local staging. Set `ACE_BACKUP_STAGING_DIR` to a directory with room for the tarball on the machine running the .NET CLI.

## Archive either source

```sh
dotnet run --project src/Ace.Tools.Cli -- backup mac-sd
dotnet run --project src/Ace.Tools.Cli -- backup nextcloud
dotnet run --project src/Ace.Tools.Cli -- backup nextcloud --local
```

The Mac command checks the removable volume at `/Volumes/media01` and streams a tarball to Azure in blocks, so it can handle a card larger than the Mac's free disk space. Pass another mount point or set `ACE_BACKUP_SD_MOUNT` for a differently named card. Keep the card mounted and stop writes during capture. Azure commits the blob in Archive after tar succeeds and the device is checked again. `backup snapshot-sd <output.tar.gz> [mount-path]` saves a local archive for transfer or later upload. Each streaming run creates a dated blob. Re-uploading the same saved file uses its SHA-256 as the blob name.

## Retrieve an archive

```sh
dotnet run --project src/Ace.Tools.Cli -- backup list nextcloud
# Set BLOB to the name shown by backup list.
dotnet run --project src/Ace.Tools.Cli -- backup show nextcloud "$BLOB"
dotnet run --project src/Ace.Tools.Cli -- backup rehydrate nextcloud "$BLOB"
dotnet run --project src/Ace.Tools.Cli -- backup show nextcloud "$BLOB.rehydrated"
dotnet run --project src/Ace.Tools.Cli -- backup download nextcloud "$BLOB.rehydrated" ./nextcloud.tar.gz
```

Use `mac-sd` instead of `nextcloud` to retrieve a card archive. Rehydration copies the original into Hot and can take several hours. Download after the copy succeeds. The CLI verifies file length and checks SHA-256 or legacy Content-MD5 when available. For Nextcloud recovery, unpack into a separate directory and follow the [Nextcloud restore procedure](https://docs.nextcloud.com/server/stable/admin_manual/maintenance/restore.html) with the installation, data, and database dump.
