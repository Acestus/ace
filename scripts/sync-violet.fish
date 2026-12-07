#!/usr/bin/env fish

set script_dir (dirname (status --current-filename))
set repo_root (realpath "$script_dir/..")

exec env --chdir="$repo_root" dotnet run --project "$repo_root/src/Ace.Tools.Cli" -- sync-violet $argv
