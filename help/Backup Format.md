# Incremented Backup Format

Incremented backup is compressed encrypted.

During incremented backup we do:
- get state of files (file, its size and hash);
- get state of storage (last saved version);
- calculate difference between files in storage and file states (difference is separately calculated for each storage);
- upload files;
- upload version state;
- upload verification scripts.

## Compressed

Structure of files in storage:
- State file;
- Verification scripts;
- Folder with version;
- Folder with version contains files with random guids instead of names in .aes256v2 format. Older files may still use .aes256v1.
- State.brotli.aes256v2 is the current state. State.brotli.aes256v1 is a temporary compatibility file.

State file is compressed with Brotli and encrypted with specified password. Each stored file is encrypted with unique password stored in state file.
