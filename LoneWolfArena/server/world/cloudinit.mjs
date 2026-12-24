// THE START-UP TEXT of a test world's machine (README.txt in this folder): what cloud-init, which every
// provider's Ubuntu 24.04 has on board, runs at the first boot. A machine that is made with it needs no
// hand and no SSH: it installs Docker, keeps itself up to date at night and starts the world.
//
//   startUp({ provider: 'azure' | 'linode', compose, over, vars })    the text; azure.mjs and linode.mjs send it
//
// vars: COMMIT and REPO always; HOST, the machine's name (Linode: the machine finds it by itself); MAIL,
// an e-mail address, only when the front shall have a second certificate authority (Caddy asks ZeroSSL,
// which wants one, when Let's Encrypt refuses); GATE only for Linode, whose API gives this text back to
// nobody. Azure's own page says to put no secret into its text, so there the machine makes its gate, and
// azure.mjs asks for it later, sealed.
//
// over: an overlay for the compose text (many.yaml, when the machine shall use all its cores; load.yaml, when
// it is there for the load test only), and with it the variables OVER (its name), BASE and the overlay's own
// (envOf and loadOf in procs.mjs). Without it nothing of that is in the text. BASE is the commit the
// machine's lasting parts were started on; nothing reads it yet, and here it always goes along with COMMIT.
// COMPOSE_PROFILES and DUEL_GUN: only when a run asked for them (extras.mjs).
//
// What the machine keeps is in one folder (HOME), for root only: compose.yaml (and over.yaml) and world.env
// (the variables) and setup.sh, which runs at every start and again after an update and leaves alone what is
// as it should be. The file STATE, one line, says where setup.sh is: "3 Docker ...", "done <commit>" or
// "FAILED at: 3 Docker ..." (systemd then tries again after half a minute). It is gone after a restart,
// so an old "done" is never taken for a new one. At Azure there is sent.sh beside it, which stops the world
// before its outgoing data costs money, and writes "STOPPED: ..." there; it then stays so over a restart.
//
// Docker comes from Docker's own archive and not from Ubuntu's: Ubuntu keeps its docker.io in "universe",
// which its promise of security updates leaves out without a subscription (22 Dec 2026: seven months old,
// twenty known holes waiting), and Docker makes packages for 24.04 for as long as Ubuntu looks after it.
// Its signing key is compared with DOCKER_KEY before apt may use it. The images are named by their hash,
// so it does not matter who hands them out: a public mirror is asked first, because Docker Hub counts
// what one address takes and a new machine's address may have had other owners.
import { gzipSync } from 'node:zlib';

export const HOME = '/opt/world';
export const STATE = '/run/world.state';
/** How many bytes a provider takes, before base64 (Azure's customData; Linode's metadata.user_data). */
export const LIMITS = { azure: 65535, linode: 16384 };
/** The fingerprint of Docker's signing key for its packages (docs.docker.com/engine/install/ubuntu). */
export const DOCKER_KEY = '9DC858229FC7DD38854AE2D88D81803C0EBFCD88';

/** A text as cloud-init and a shell can unpack it (base64 -d | gunzip). */
export const packed = (text) => gzipSync(text, { level: 9 }).toString('base64');

const FORM = {
  HOST: /^[a-z0-9-]+(?:\.[a-z0-9-]+)+$/,
  GATE: /^[a-z0-9]{24,40}$/,
  COMMIT: /^[0-9a-f]{40}$/,
  REPO: /^https:\/\/[a-z0-9.-]+\/[A-Za-z0-9_./-]+$/,
  MAIL: /^[A-Za-z0-9][A-Za-z0-9._+-]*@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+$/,
  OVER: /^(?:many|load)\.yaml$/,
  BASE: /^[0-9a-f]{40}$/,
  MATCH_PROCS: /^(?:[1-9]|[12]\d|3[0-2])$/,
  MATCH_CPUS: /^\d{1,2}(?:\.\d{1,2})?$/,
  MATCH_MEM: /^\d{3,5}m$/,
  MATCH_PIDS: /^\d{2,4}$/,
  FRONT_CPUS: /^\d{1,2}(?:\.\d{1,2})?$/,
  COMPOSE_PROFILES: /^fill$/,
  DUEL_GUN: /^(?:pick|deal)$/,
};

/** The variables as compose's file for them, each looked at: this file is read by a shell that is root. */
export function envFile(vars) {
  for (const [k, v] of Object.entries(vars)) if (!Object.hasOwn(FORM, k) || !FORM[k].test(v)) throw new Error(`${k} has not the form it should have`);
  const { MAIL, ...rest } = vars;
  return Object.entries(MAIL ? { ...rest, CERTS: `email ${MAIL}` } : rest).map(([k, v]) => `${k}=${v}\n`).join('');
}

// Linode names a machine after its address, which is only known when it is there
const OWN_NAME = `
if ! grep -q '^HOST=' world.env; then
  step '6 its own name'
  T=$(curl -fsS -m 10 -X PUT -H 'Metadata-Token-Expiry-Seconds: 300' http://169.254.169.254/v1/token)
  A=$(curl -fsS -m 10 -H "Metadata-Token: $T" http://169.254.169.254/v1/network | sed -nE 's/^ipv4\\.public: ([0-9.]+).*/\\1/p' | head -n 1)
  [ -n "$A" ]
  echo "HOST=$(echo "$A" | tr . -).ip.linodeusercontent.com" >>world.env
fi`;

// Azure turns the public address into a private one outside of the machine, and whether a machine reaches
// itself that way is written nowhere. So its own check asks for the public name, with the certificate and
// all, but at the machine's own door, and so do the scripted players, where this text has them. (That the
// name leads here from outside, the authority has looked at before it gave the certificate, and the check
// from outside looks again.)
const NEAR = `
{
  echo services:
  for s in check fill; do
    ! grep -q "^  $s:" compose.yaml || echo "  $s: { extra_hosts: [\\"$(sed -n 's/^HOST=//p' world.env):host-gateway\\"] }"
  done
} >near.yaml`;

// (sent.sh has stopped the world: a restart of the machine at night, or after a sleep, is no reason to begin
// again. azure.mjs takes the file away when somebody says up or update)
const STILL = `
if [ -e stopped ]; then
  step "$(cat stopped)"
  exit 0
fi`;

/** setup.sh for one provider, whole; over: with an overlay. */
export const setupText = (provider, over = false) => setup(provider === 'linode', over);
const setup = (linode, over) => `#!/bin/bash
# THE MACHINE of a test world (made by world/cloudinit.mjs). Safe to run again at any time.
set -euo pipefail
umask 022
R=\${ROOT:-} # (a test's own folder; nothing on a machine)
W=$R${HOME}
export DEBIAN_FRONTEND=noninteractive NEEDRESTART_MODE=a
S=$R${STATE}
step() { echo "$*" >"$S"; }
trap 'c=$?; [ $c = 0 ] || step "FAILED at: $(cat "$S")"' EXIT
put() { # <file>: takes what comes in, if it is not there already (the file new: something was)
  local text; text=$(cat)
  [ "$(cat "$R$1" 2>/dev/null)" != "$text" ] || return 0
  mkdir -p "$(dirname "$R$1")"
  echo "$text" >"$R$1"
  : >"$W/new"
}
chmod 700 "$W"

step '1 no way in but 80 and 443'
systemctl disable --now ssh.socket ssh.service 2>/dev/null || true
systemctl mask ssh.socket ssh.service 2>/dev/null || true

step '2 security updates at 2 to 4 in the night in India'
put /etc/apt/apt.conf.d/52world <<'E'
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
Unattended-Upgrade::Allowed-Origins { "Docker:noble"; };
Unattended-Upgrade::Automatic-Reboot "true";
Unattended-Upgrade::Automatic-Reboot-WithUsers "true";
Unattended-Upgrade::Automatic-Reboot-Time "22:00";
E
for t in 'apt-daily 20:30' 'apt-daily-upgrade 21:00'; do
  put "/etc/systemd/system/\${t% *}.timer.d/world.conf" <<E
[Timer]
OnCalendar=
OnCalendar=*-*-* \${t#* }:00 UTC
RandomizedDelaySec=10m
E
done
put /etc/docker/daemon.json <<'E'
{
  "log-driver": "json-file",
  "log-opts": { "max-size": "2m", "max-file": "2" },
  "live-restore": true,
  "registry-mirrors": ["https://mirror.gcr.io"]
}
E

# (its program answers a little before all of it is there, and a restart may come just then: so both are asked)
if ! docker compose version >/dev/null 2>&1 || [ "$(dpkg-query -W -f '\${db:Status-Status}' docker-ce 2>/dev/null)" != installed ]; then
  step '3 Docker, its key first'
  K=/etc/apt/keyrings/docker.asc
  mkdir -p "$R/etc/apt/keyrings"
  curl -fsSL -m 60 --retry 5 --retry-all-errors -o "$R$K" https://download.docker.com/linux/ubuntu/gpg
  if [ "$(gpg --batch --show-keys --with-colons "$R$K" | awk -F: '$1=="pub"{p=1} $1=="fpr"&&p{print $10;p=0}')" != ${DOCKER_KEY} ]; then
    rm -f "$R$K"
    exit 1
  fi
  put /etc/apt/sources.list.d/docker.sources <<E
Types: deb
URIs: https://download.docker.com/linux/ubuntu
Suites: noble
Components: stable
Signed-By: $K
E
  step '3 Docker, its packages'
  dpkg --force-confold --configure -a # (an install that a restart cut off)
  apt-get -q -o Acquire::Retries=5 update
  apt-get -q -y -o Acquire::Retries=5 -o DPkg::Lock::Timeout=600 -o Dpkg::Options::=--force-confold --no-install-recommends install \\
    docker-ce docker-ce-cli containerd.io docker-compose-plugin chrony unattended-upgrades${linode ? ' git' : ''}
fi
if [ -e "$W/new" ]; then
  systemctl daemon-reload
  systemctl restart apt-daily.timer apt-daily-upgrade.timer
  systemctl enable --now chrony unattended-upgrades docker ${linode ? 'world-follow' : 'world-sent'}.timer
  rm "$W/new"
fi

# (4 GB have room to spare: the whole world takes less than one. With 2 GB it helps while it installs)
if [ "$(awk '/^MemTotal/{print $2}' "$R/proc/meminfo")" -lt 3000000 ] && ! grep -q '^/swapfile ' "$R/etc/fstab"; then
  step '4 a swap file'
  swapoff "$R/swapfile" 2>/dev/null || true
  rm -f "$R/swapfile"
  fallocate -l 1G "$R/swapfile"
  chmod 600 "$R/swapfile"
  mkswap "$R/swapfile" >/dev/null
  swapon "$R/swapfile"
  put /etc/sysctl.d/60-world.conf <<<'vm.swappiness = 10'
  sysctl -q -p "$R/etc/sysctl.d/60-world.conf"
  echo '/swapfile none swap sw 0 0' >>"$R/etc/fstab" # (last: it says that all of it is done)
fi

step '5 no container reaches the addresses where a provider tells a machine about itself'
shut() { iptables -C DOCKER-USER "$@" 2>/dev/null || iptables -I DOCKER-USER "$@"; }
shut -d 169.254.169.254 -j DROP
shut -d 168.63.129.16 -p tcp -m multiport --dports 80,32526 -j DROP

cd "$W"
chmod 600 world.env
if ! grep -q '^GATE=' world.env; then
  step '6 the gate'
  echo "GATE=$(head -c 4096 /dev/urandom | LC_ALL=C tr -dc a-z0-9 | head -c 32)" >>world.env
fi${linode ? OWN_NAME : NEAR + STILL}

step '7 the images'
world() { docker compose -p wolf-world --env-file world.env -f compose.yaml${over ? ' -f over.yaml' : ''}${linode ? '' : ' -f near.yaml'} "$@"; }
world pull -q --policy missing
step '8 the world'
# (scripted players that are not asked for any more: up alone would let them play on)
grep -q '^COMPOSE_PROFILES=' world.env || ! grep -q '^  fill:' compose.yaml || world --profile fill rm -sf fill
world up -d --remove-orphans
step "done $(sed -n 's/^COMMIT=//p' world.env)"
`;

const UNIT = `[Unit]
Description=The test world
Wants=network-online.target
After=network-online.target docker.service
StartLimitIntervalSec=0
[Service]
Type=oneshot
RemainAfterExit=yes
ExecStart=${HOME}/setup.sh
Restart=on-failure
RestartSec=30
[Install]
WantedBy=multi-user.target
`;

const follow = (over) => `#!/bin/bash
# The way to another commit where a provider has no way to run a command on a machine: the machine reads
# its own tags (only the account's owner sets them) and takes the one commit-<40 characters> it finds there.
# git compares what it gets with that hash, so nobody on the way can put in anything else.
set -euo pipefail
cd "\${ROOT:-}${HOME}"
T=$(curl -fsS -m 10 -X PUT -H 'Metadata-Token-Expiry-Seconds: 60' http://169.254.169.254/v1/token)
want=$(curl -fsS -m 10 -H "Metadata-Token: $T" -H 'Accept: application/json' http://169.254.169.254/v1/instance | grep -oE '"commit-[0-9a-f]{40}"' | tr -d '"' | cut -c 8- | sort -u || true)
[ \${#want} = 40 ] || exit 0
[ "$want" != "$(sed -n 's/^COMMIT=//p' world.env)" ] || exit 0
rm -rf next
git init -q next
git -C next remote add origin "$(sed -n 's/^REPO=//p' world.env)"
git -C next fetch -q --depth 1 --filter=blob:none origin "$want"
[ "$(git -C next rev-parse FETCH_HEAD)" = "$want" ]
git -C next show FETCH_HEAD:LoneWolfArena/server/world/compose.yaml >compose.new
umask 077
${over ? `git -C next show "FETCH_HEAD:LoneWolfArena/server/world/$(sed -n 's/^OVER=//p' world.env)" >over.new
sed -E "s/^(COMMIT|BASE)=.*/\\1=$want/" world.env >env.new
mv over.new over.yaml` : 'sed "s/^COMMIT=.*/COMMIT=$want/" world.env >env.new'}
mv compose.new compose.yaml
mv env.new world.env
systemctl restart --no-block world.service
`;

// (Azure only: Linode's price has 4 TB of it inside.) Nothing at Azure stops a machine that sends too much,
// and its mail about the cost may be three days late.
const SENT = `#!/bin/bash
# What leaves this machine costs money after the first 100 GB of a month. This looks every two minutes: at
# 80 GB the world is stopped, and once more at every 20 GB after that when somebody has started it again.
set -euo pipefail
R=\${ROOT:-}
cd "$R${HOME}"
card=$(ip -o -4 route show default | sed -nE '1s/.* dev ([^ ]+).*/\\1/p')
now=$(cat "$R/sys/class/net/$card/statistics/tx_bytes")
month='' sum=0 last=0 stop=80
read -r month sum last stop 2>/dev/null <sent || true
[ "$now" -ge "$last" ] || last=0 # (after a restart the card counts from nothing)
if [ "$month" != "$(date -u +%Y-%m)" ]; then month=$(date -u +%Y-%m) sum=0 stop=80; fi
sum=$((sum + now - last))
gb=$((sum / 1000000000))
if [ "$gb" -ge "$stop" ]; then
  stop=$((gb + 20))
  docker compose -p wolf-world stop
  echo "STOPPED: $gb GB have left this machine in this month, and after 100 each one costs money. Started again, the world stops once more at $stop" >stopped
  cat stopped >"$R${STATE}"
fi
echo "$month $sum $now $stop" >sent.new
mv sent.new sent
`;

/** The whole text. It throws when a value has not its form, or the text is longer than the provider takes. */
export function startUp({ provider, compose, over, vars }) {
  const limit = LIMITS[provider];
  if (!limit) throw new Error(`no start-up text for ${provider}`);
  const linode = provider === 'linode';
  if (linode !== Object.hasOwn(vars, 'GATE')) throw new Error(linode ? 'GATE is missing' : 'no secret goes into this text: the machine makes its GATE itself');
  for (const k of ['COMMIT', 'REPO', ...(linode ? [] : ['HOST'])]) if (!vars[k]) throw new Error(`${k} is missing`);
  if (Boolean(over) !== Object.hasOwn(vars, 'OVER')) throw new Error('the overlay and its variables go together');
  const file = (path, mode, content) => `- path: ${path}\n  permissions: "${mode}"\n  content: |\n${content.replace(/\n+$/, '').split('\n').map((l) => (l ? `    ${l}` : '')).join('\n')}\n`;
  const zipped = (name, content) => `- path: ${HOME}/${name}\n  permissions: "0600"\n  encoding: gz+b64\n  content: ${packed(content)}\n`;
  const often = (name, content, first, then) => file(`${HOME}/${name}.sh`, '0700', content)
    + file(`/etc/systemd/system/world-${name}.service`, '0644', `[Service]\nType=oneshot\nExecStart=${HOME}/${name}.sh\n`)
    + file(`/etc/systemd/system/world-${name}.timer`, '0644', `[Timer]\nOnBootSec=${first}\nOnUnitInactiveSec=${then}\n[Install]\nWantedBy=timers.target\n`);
  const text = `#cloud-config
# THE START-UP TEXT of a test world's machine (made by world/cloudinit.mjs, which says what it does)
timezone: Etc/UTC
ssh_pwauth: false
disable_root: true
write_files:
${file(`${HOME}/world.env`, '0600', envFile(vars))}${zipped('compose.yaml', compose)}${over ? zipped('over.yaml', over) : ''}${file(`${HOME}/setup.sh`, '0700', setup(linode, Boolean(over)))}${file('/etc/systemd/system/world.service', '0644', UNIT)}${linode ? often('follow', follow(Boolean(over)), '5m', '1m') : often('sent', SENT, '3m', '2m')}runcmd:
- [systemctl, daemon-reload]
- [systemctl, enable, --now, --no-block, world.service]
`;
  const size = Buffer.byteLength(text);
  if (size > limit) throw new Error(`the start-up text has ${size} bytes, and the provider takes ${limit}`);
  return text;
}
