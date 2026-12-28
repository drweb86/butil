#!/bin/bash

set -euo pipefail

LATEST_SOURCES=false
for arg in "$@"; do
    if [[ "$arg" == "--latest" ]]; then
        echo "Using latest sources! Not sources related to version."
        LATEST_SOURCES=true
    fi
done

sourceCodeInstallationDirectory=/usr/local/src/butil
binariesInstallationDirectory=/usr/local/butil

if [ "${EUID}" -eq 0 ]; then
    echo "Please do not run this script with sudo, root permissions"
    exit 1
fi

umask 077
if [ -z "${HOME:-}" ] || [ ! -d "${HOME}" ] || [ ! -w "${HOME}" ]; then
    echo "HOME must be a writable directory." >&2
    exit 1
fi
cache_root="${XDG_CACHE_HOME:-${HOME}/.cache}"
mkdir -p "${cache_root}"
workdir=$(mktemp -d "${cache_root}/butil-install.XXXXXXXXXX")
chmod 700 "${workdir}"
export TMPDIR="${workdir}"
cleanup() {
    rm -rf "${workdir}"
}
trap cleanup EXIT

download() {
    local url=$1
    local destination=$2
    wget --https-only -O "${destination}" "${url}" </dev/null
}

echo
echo Install .Net 11
echo
dotnet_install_script="${workdir}/dotnet-install.sh"
download "https://dot.net/v1/dotnet-install.sh" "${dotnet_install_script}"
if ! grep -q "dotnet-install" "${dotnet_install_script}"; then
    echo "Downloaded .NET install script failed a basic content check." >&2
    exit 1
fi
chmod 700 "${dotnet_install_script}"
"${dotnet_install_script}" --channel 11.0 </dev/null
export DOTNET_ROOT="${DOTNET_ROOT:-${HOME}/.dotnet}"
export PATH="${DOTNET_ROOT}:${PATH}"
if ! command -v dotnet >/dev/null 2>&1; then
    echo "dotnet was not found after installing the .NET SDK." >&2
    exit 1
fi
sudo env DEBIAN_FRONTEND=noninteractive apt-get install -y dbus-x11 cron unzip fonts-noto-color-emoji </dev/null
echo

echo
echo Cleaning installation directories
echo
sudo rm -rf "${sourceCodeInstallationDirectory}"
sudo rm -rf "${binariesInstallationDirectory}"

echo
echo Get source code
echo
version=$(wget --https-only -qO- "https://api.github.com/repos/drweb86/butil/releases/latest" </dev/null | grep '"tag_name"' | cut -d'"' -f4)
if [[ ! "${version}" =~ ^[0-9]{4}\.[0-9]{2}\.[0-9]{2}$ ]]; then
    echo "Unexpected release version: ${version}" >&2
    exit 1
fi
echo "Latest release: ${version}"

source_zip="${workdir}/butil-src.zip"
extract_dir="${workdir}/src"
mkdir -p "${extract_dir}"

if [ "${LATEST_SOURCES}" = true ]; then
    download "https://github.com/drweb86/butil/archive/refs/heads/master.zip" "${source_zip}"
else
    download "https://github.com/drweb86/butil/archive/refs/tags/${version}.zip" "${source_zip}"
fi

if unzip -Z -1 "${source_zip}" | grep -Eq '(^/|(^|/)\.\.(/|$))'; then
    echo "Source archive contains unsafe paths." >&2
    exit 1
fi
unzip -q -o "${source_zip}" -d "${extract_dir}" </dev/null

shopt -s nullglob
source_trees=("${extract_dir}"/butil-*)
shopt -u nullglob
if [ "${#source_trees[@]}" -ne 1 ] || [ ! -d "${source_trees[0]}" ]; then
    echo "Expected exactly one butil-* directory in the source archive." >&2
    exit 1
fi
source_tree="${source_trees[0]}"

sudo mkdir -p /usr/local/src
sudo cp -a "${source_tree}" "${sourceCodeInstallationDirectory}"

echo
echo Building
echo
publish_dir="${workdir}/publish"
mkdir -p "${publish_dir}"
(
    cd "${source_tree}/sources"
    dotnet publish "/p:Version=${version}" "/p:AssemblyVersion=${version}" -c Release --property:PublishDir="${publish_dir}" --use-current-runtime --self-contained
)
if [ ! -f "${publish_dir}/butil-ui.Desktop" ] || [ ! -f "${publish_dir}/butilc" ]; then
    echo "Publish did not produce the expected BUtil binaries." >&2
    exit 1
fi

sudo mkdir -p "${binariesInstallationDirectory}"
sudo cp -a "${publish_dir}/." "${binariesInstallationDirectory}/"
sudo chmod 755 "${binariesInstallationDirectory}/butil-ui.Desktop" "${binariesInstallationDirectory}/butilc"

echo
echo Prepare PNG icon for Gnome, ico files are not handled
echo
sudo cp "${source_tree}/help/Assets/Icon 120x120.png" "${binariesInstallationDirectory}/Icon 120x120.png"
sudo chmod 644 "${binariesInstallationDirectory}/Icon 120x120.png"

echo
echo Prepare shortcut
echo

temporaryShortcut="${workdir}/BUtil.desktop"
cat > "${temporaryShortcut}" << EOL
[Desktop Entry]
Encoding=UTF-8
Version=${version}
Name=BUtil
GenericName=Incremental backup, Synchronization, Import media
Categories=Incremental backup;Synchronization;Import media
Comment=BUtil creates incremental backups, incremental synchronization and imports multimedia on your PC with deduplication and FTPS, SMB/CIFS, MTP transports support for Windows and Linux.
Type=Application
Terminal=false
Exec=${binariesInstallationDirectory}/butil-ui.Desktop
Icon=${binariesInstallationDirectory}/Icon 120x120.png
StartupWMClass=butil-ui.Desktop
EOL
chmod 644 "${temporaryShortcut}"

echo
echo Create shortcut in /usr/share/applications/BUtil.desktop
echo
sudo install -m 644 "${temporaryShortcut}" /usr/share/applications/BUtil.desktop
gio set "/usr/share/applications/BUtil.desktop" metadata::trusted true || true

desktopDir=$(xdg-user-dir DESKTOP)
if [ -n "${desktopDir}" ] && [ -d "${desktopDir}" ]; then
    shortcutFile="${desktopDir}/BUtil.desktop"
    echo
    echo Create shortcut in "${shortcutFile}"
    echo
    cp "${temporaryShortcut}" "${shortcutFile}"
    chmod 755 "${shortcutFile}"
    gio set "${shortcutFile}" metadata::trusted true || true
fi

echo
echo
echo Everything is completed 
echo
echo
echo Application was installed too:
echo
echo Binaries: ${binariesInstallationDirectory}
echo Sources: ${sourceCodeInstallationDirectory}
echo
echo Shortcut on desktop and for quick search are provisioned for UI tool.
echo Console tool: ${binariesInstallationDirectory}/butilc
echo
echo
sleep 2m
