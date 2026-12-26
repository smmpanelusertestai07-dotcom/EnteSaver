#!/bin/bash
# THE START TEXT of a match host of the live game (server/house/HOUSE.txt), for a machine with Ubuntu 24.04: in
# the field "user data" of its provider (cloud-init runs it once), or by hand as root. It may be shown, pasted
# and logged: NOTHING IN IT IS SECRET, the machine makes its keys itself. Made by house.mjs text.
set -euo pipefail
umask 022
case '@NAME@' in @*) echo 'start.sh: this is only the form of the text: house.mjs text fills it in' >&2 && exit 2 ;; esac
W=${ROOT:-}/opt/house
mkdir -p "$W/at"
chmod 700 "$W"
cat >"$W/house.env" <<'END_OF_ENV'
NAME=@NAME@
HOST=@HOST@
API=@API@
REPO=@REPO@
COMMIT=@COMMIT@
CORES=@CORES@
FREE_GB=@FREE_GB@
HOURS=@HOURS@
SEAL=@SEAL@
SIGN=@SIGN@
ORDERS=@ORDERS@
RESERVE=@RESERVE@
CERTS=@CERTS@
JOINED=no
END_OF_ENV
chmod 600 "$W/house.env"
# A machine for tests has a clock of its own: so many hours after each start it switches itself off, whatever runs on it.
# It stands before all else: also a machine that never gets well goes off.
H=$(sed -n 's/^HOURS=//p' "$W/house.env")
if [ -n "$H" ]; then
  cat >"${ROOT:-}/etc/systemd/system/house-clock.service" <<'END_OF_CLOCK'
[Unit]
Description=The match host: its time is over
[Service]
Type=oneshot
ExecStart=/usr/bin/systemctl poweroff -i
END_OF_CLOCK
  cat >"${ROOT:-}/etc/systemd/system/house-clock.timer" <<END_OF_TIMER
[Timer]
OnBootSec=${H}h
AccuracySec=1min
[Install]
WantedBy=timers.target
END_OF_TIMER
  systemctl daemon-reload
  systemctl enable --now house-clock.timer
fi
cat >"$W/begin.sh" <<'END_OF_BEGIN'
#!/bin/bash
# The first step of every start of this machine: no SSH, the kit of the commit in house.env, then its setup.sh.
# begin.sh <commit> only fetches that commit; git compares every file with it, so nobody on the way changes one.
set -euo pipefail
umask 022
R=${ROOT:-}
W=$R/opt/house
step() {
  echo "$*" >"$R/run/house.state"
  echo "house: $*"
  echo "house: $*" 2>/dev/null >"$R/dev/console" || true
}
kit() {
  local n=$W/at/new
  [ ! -d "$W/at/$1" ] || return 0
  rm -rf "$n"
  git init -q "$n"
  git -C "$n" remote add origin "$(sed -n 's/^REPO=//p' "$W/house.env")"
  git -C "$n" config http.lowSpeedLimit 1000 # (bytes a second: a line that falls silent ends after a minute)
  git -C "$n" config http.lowSpeedTime 60
  git -C "$n" sparse-checkout set LoneWolfArena/server/{house,match,world,relay/src}
  git -C "$n" fetch -q --depth 1 --filter=blob:none origin "$1"
  git -C "$n" checkout -q FETCH_HEAD
  [ "$(git -C "$n" rev-parse HEAD)" = "$1" ]
  sync -f "$n" # (whole on the disk before it gets its name: the power may go right after)
  mv "$n" "$W/at/$1"
}
if [ $# = 1 ]; then
  trap 'rm -rf "$W/at/new"' EXIT # (half of it would only take the disk's room)
  kit "$1"
  exit
fi
exec 9>"$R/run/house.lock"
flock -w 7200 9
trap 'c=$?; [ $c = 0 ] || step "FAILED at: $(cat "$R/run/house.state")"' EXIT
step '1 no way in but 80 and 443'
systemctl disable --now ssh.socket ssh.service 2>/dev/null || true
systemctl mask ssh.socket ssh.service 2>/dev/null || true
step '2 this is Ubuntu 24.04, and the kit comes from the repository'
grep -q '^VERSION_ID="24.04"' "$R/etc/os-release"
if [ -d "$W/before" ]; then # (a restart came in the middle of a change: back to what ran before it)
  for f in "$W/before/"*; do [ ! -e "$f" ] || mv -f "$f" "$W/"; done
  rm -rf "$W/before"
fi
C=$(sed -n 's/^COMMIT=//p' "$W/house.env")
if [ ! -d "$W/at/$C" ]; then
  if ! command -v git >/dev/null; then
    apt-get -q -o Acquire::Retries=5 -o DPkg::Lock::Timeout=600 update
    DEBIAN_FRONTEND=noninteractive apt-get -q -y -o Acquire::Retries=5 -o DPkg::Lock::Timeout=600 --no-install-recommends install git
  fi
  kit "$C"
fi
trap - EXIT
exec "$W/at/$C/LoneWolfArena/server/house/machine/setup.sh"
END_OF_BEGIN
chmod 700 "$W/begin.sh"
cat >"${ROOT:-}/etc/systemd/system/house.service" <<'END_OF_UNIT'
[Unit]
Description=The match host
Wants=network-online.target
After=network-online.target docker.service
StartLimitIntervalSec=0
[Service]
Type=oneshot
RemainAfterExit=yes
ExecStart=/opt/house/begin.sh
Restart=on-failure
RestartSec=30
[Install]
WantedBy=multi-user.target
END_OF_UNIT
systemctl daemon-reload
systemctl enable house.service
systemctl restart --no-block house.service
