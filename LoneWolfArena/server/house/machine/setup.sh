#!/bin/bash
# THE MACHINE AS house.env SAYS IT SHALL BE (house/HOUSE.txt). begin.sh runs it at every start, order.sh after
# every change ("only": without the look at the end). Safe to run again at any time: what is as it should be is
# left alone. Each step is one line in the state.
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
export DEBIAN_FRONTEND=noninteractive NEEDRESTART_MODE=a
trap 'c=$?; [ $c = 0 ] || step "FAILED at: $(cat "$R/run/house.state")"' EXIT
# The fingerprint of Docker's signing key for its packages (docs.docker.com/engine/install/ubuntu)
DOCKER_KEY=9DC858229FC7DD38854AE2D88D81803C0EBFCD88

put() { # <file>: takes what comes in, if it is not there already (the file new: something was)
  local text
  text=$(cat)
  [ "$(cat "$R$1" 2>/dev/null)" != "$text" ] || return 0
  mkdir -p "$(dirname "$R$1")"
  echo "$text" >"$R$1"
  : >"$W/new"
}

again() { # <command ...>: until it works, for some minutes: a new machine's own first update may have the packages in its hand
  local i
  for ((i = 0; i < 30; i++)); do
    ! "$@" || return 0
    sleep "${PAUSE:-10}"
  done
  return 1
}

mkdir -p "$W/facts" "$W/seen" "$W/box"
chown 1000:1000 "$W/seen" "$W/box" # (the keeper writes there, and runs as nobody in particular)
ln -sfn "at/$(val COMMIT)/LoneWolfArena/server" "$W/now.new"
mv -T "$W/now.new" "$W/now"
# (an order that was made before this machine is not for this machine)
[ -s "$W/number" ] || date +%s | take "$W/number"

step '3 every minute a look, updates in the night, and nothing else by itself'
for u in minute order night; do
  put "/etc/systemd/system/house-$u.service" <<END
[Unit]
Description=The match host: $u.sh
After=docker.service
[Service]
Type=oneshot
ExecStart=/opt/house/now/house/machine/$u.sh
Nice=10
CPUWeight=20
IOSchedulingClass=idle
END
done
put /etc/systemd/system/house-minute.timer <<'END'
[Timer]
OnBootSec=60
OnUnitInactiveSec=50
AccuracySec=1s
[Install]
WantedBy=timers.target
END
# (03:30 to 05:30 in India: first the updates, then a restart if one of them needs it and no match runs)
put /etc/systemd/system/house-night.timer <<'END'
[Timer]
OnCalendar=*-*-* 22:20/5:00 UTC
OnCalendar=*-*-* 23:00/5:00 UTC
[Install]
WantedBy=timers.target
END
put /etc/apt/apt.conf.d/52house <<'END'
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
Unattended-Upgrade::Allowed-Origins { "Docker:noble"; };
Unattended-Upgrade::Automatic-Reboot "false";
END
for t in 'apt-daily 21:45' 'apt-daily-upgrade 22:05'; do
  put "/etc/systemd/system/${t% *}.timer.d/house.conf" <<END
[Timer]
OnCalendar=
OnCalendar=*-*-* ${t#* }:00 UTC
RandomizedDelaySec=5m
Persistent=false
END
  put "/etc/systemd/system/${t% *}.service.d/house.conf" <<'END'
[Service]
Nice=19
CPUWeight=10
IOSchedulingClass=idle
END
done
if [ -e "$W/new" ]; then
  systemctl daemon-reload
  systemctl restart apt-daily.timer apt-daily-upgrade.timer
  systemctl enable --now house-minute.timer house-night.timer
fi
# (these take the processor at hours of their own, and nothing here needs them)
for u in snapd.socket snapd.service snapd.seeded.service snapd.snap-repair.timer fwupd-refresh.timer motd-news.timer man-db.timer ua-timer.timer; do
  systemctl disable --now $u 2>/dev/null || true
done

HAD=$(cat "$R/etc/docker/daemon.json" 2>/dev/null || true)
put /etc/docker/daemon.json <<'END'
{
  "log-driver": "json-file",
  "log-opts": { "max-size": "2m", "max-file": "2" },
  "live-restore": true,
  "registry-mirrors": ["https://mirror.gcr.io"]
}
END
# (its program answers a little before all of it is there, and a restart may come just then: so both are asked)
if ! docker compose version >/dev/null 2>&1 || [ "$(dpkg-query -W -f '${db:Status-Status}' docker-ce 2>/dev/null)" != installed ] || ! command -v chronyc >/dev/null; then
  step '4 Docker, its key first'
  K=/etc/apt/keyrings/docker.asc
  mkdir -p "$R/etc/apt/keyrings"
  curl -fsSL -m 60 --retry 5 --retry-all-errors -o "$R$K" https://download.docker.com/linux/ubuntu/gpg
  if [ "$(gpg --batch --show-keys --with-colons "$R$K" | awk -F: '$1=="pub"{p=1} $1=="fpr"&&p{print $10;p=0}')" != $DOCKER_KEY ]; then
    rm -f "$R$K"
    exit 1
  fi
  put /etc/apt/sources.list.d/docker.sources <<END
Types: deb
URIs: https://download.docker.com/linux/ubuntu
Suites: noble
Components: stable
Signed-By: $K
END
  step '4 Docker, its packages'
  again dpkg --force-confold --configure -a # (an install that a restart cut off)
  again apt-get -q -o Acquire::Retries=5 -o DPkg::Lock::Timeout=600 update
  again apt-get -q -y -o Acquire::Retries=5 -o DPkg::Lock::Timeout=600 -o Dpkg::Options::=--force-confold --no-install-recommends install \
    docker-ce docker-ce-cli containerd.io docker-compose-plugin chrony unattended-upgrades
fi
if [ -e "$W/new" ]; then
  systemctl enable --now chrony unattended-upgrades docker
  [ "$HAD" = "$(cat "$R/etc/docker/daemon.json")" ] || systemctl restart docker
  rm "$W/new"
fi

if ! grep -q '^/swapfile ' "$R/etc/fstab"; then
  step '5 a memory reserve'
  swapoff "$R/swapfile" 2>/dev/null || true
  rm -f "$R/swapfile"
  fallocate -l 1G "$R/swapfile"
  chmod 600 "$R/swapfile"
  mkswap "$R/swapfile" >/dev/null
  swapon "$R/swapfile"
  put /etc/sysctl.d/60-house.conf <<<'vm.swappiness = 10'
  sysctl -q -p "$R/etc/sysctl.d/60-house.conf"
  rm -f "$W/new"
  echo '/swapfile none swap sw 0 0' >>"$R/etc/fstab" # (last: it says that all of it is done)
fi

step '6 the firewall inside'
FIRE='set'
CARD=$(ip -o -4 route show default | sed -nE '1s/.* dev ([^ ]+).*/\1/p')
rule() { "$@" 2>/dev/null || FIRE="not whole: $*"; }
chain() { # <iptables | ip6tables> <name> <the chain that asks it first>: empty, and asked
  "$1" -N "$2" 2>/dev/null || true
  rule "$1" -F "$2"
  "$1" -C "$3" -j "$2" 2>/dev/null || rule "$1" -I "$3" -j "$2"
}
# Nobody outside starts a conversation with the machine itself (80 and 443 lead into a container and do not come by
# here; what it needs itself, its own address, is let in before the last line shuts the rest out).
for t in 'iptables icmp 68' 'ip6tables ipv6-icmp 546'; do
  read -r t icmp dhcp <<<"$t"
  chain "$t" HOUSE-IN INPUT
  rule "$t" -A HOUSE-IN ! -i "$CARD" -j RETURN
  rule "$t" -A HOUSE-IN -m conntrack --ctstate RELATED,ESTABLISHED -j RETURN
  rule "$t" -A HOUSE-IN -p "$icmp" -j RETURN
  rule "$t" -A HOUSE-IN -p udp --dport "$dhcp" -j RETURN
  rule "$t" -A HOUSE-IN -j DROP
done
# No container reaches the addresses where a provider tells a machine about itself (names are asked for at the same
# address at some of them: that stays open). And one caller gets no more connections than a whole mobile network behind
# one address needs: 600 at the same time, 50 new ones a second, 400 at once when all come back after a restart.
chain iptables HOUSE-NET DOCKER-USER
for p in udp tcp; do rule iptables -A HOUSE-NET -d 169.254.169.254 -p $p ! --dport 53 -j DROP; done
rule iptables -A HOUSE-NET -d 168.63.129.16 -p tcp -m multiport --dports 80,32526 -j DROP
rule iptables -A HOUSE-NET ! -i "$CARD" -j RETURN
rule iptables -A HOUSE-NET -p tcp --syn -m connlimit --connlimit-above 600 --connlimit-mask 32 -j DROP
rule iptables -A HOUSE-NET -p tcp --syn -m hashlimit --hashlimit-name house --hashlimit-mode srcip --hashlimit-above 50/second --hashlimit-burst 400 -j DROP
echo "$FIRE" | take "$W/fire"

if [ ! -s "$W/keys.env" ] || [ ! -s "$W/own.pub" ]; then
  step '7 the keys of this machine'
  [ -s "$W/keys.env" ] || printf 'MATCH_TICKET_KEY=%s\nMATCH_SERVER_KEY_NODE=%s\n' "$(openssl rand -hex 32)" "$(openssl rand -hex 32)" | take "$W/keys.env"
  OWN=$(openssl genpkey -algorithm X25519 -outform DER | base64 -w 0) # (the last 32 bytes of this form are the key)
  base64 -d <<<"$OWN" | tail -c 32 | base64 | take "$W/own.key"
  base64 -d <<<"$OWN" | openssl pkey -inform DER -pubout -outform DER | tail -c 32 | base64 | take "$W/own.pub"
fi
[ -e "$W/limits.env" ] || take "$W/limits.env" </dev/null
run_env

step '8 the images'
LIMIT=${PULL_S:-1200} house pull -q --policy missing # (what has come by then stays, and is not fetched again)
step '9 the match server'
if [ -e "$W/stopped" ]; then # (an order said stop: the state is there all the same)
  house up -d --remove-orphans front keeper
else
  house up -d --remove-orphans
fi
[ -s "$W/boxed" ] || keys_into_box
step "done $(val COMMIT)"

# At a start of the machine: is it all up, and does a whole match run on it? What it says goes into the state.
if [ "${1:-}" != only ] && [ ! -e "$W/stopped" ] && well 300 && [ "$(val JOINED)" = no ]; then
  prove || true
fi
