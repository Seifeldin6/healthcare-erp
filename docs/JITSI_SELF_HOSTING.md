# Self-Hosting Jitsi Meet for Consultations

Step-by-step setup of a self-hosted Jitsi Meet server (docker-jitsi-meet) that accepts only the video tokens issued by the Healthcare ERP API, with a TURN server for patients behind strict networks. This is the setup required before real patients use video consultations (rules.md VIDEO; Product Vision section 8). For demos and testing, JaaS needs no server: see `docs/DOCKER_DEPLOYMENT_GUIDE.md` section 5.

## 1. How the API and Jitsi work together

- The consultant starts a call with `POST /api/v1/consultations/{id}/start-video`. The API creates a random room name (128 random bits, for example `consultation-3f9c...`) and returns the consultant's token.
- The patient (and the consultant again, for example after a reconnect) calls `POST /api/v1/consultations/{id}/join-video` and receives its own token. Tokens are issued only while the call is active, and only to the patient and the consultant of that consultation.
- Each token is a JWT signed with the shared secret (HS256). It carries:
  - `iss` = `Jitsi:AppId`, `aud` = `Jitsi:Audience` (default `jitsi`), `sub` = `Jitsi:Subject` (default `*`);
  - `room` = the exact room name (lowercase);
  - `exp` = now + `Video:TokenLifetimeMinutes` (default 10), `nbf` 30 seconds in the past to absorb clock drift;
  - `context.user`: `id` (user id), `name`, `moderator` (true for the consultant), `affiliation` (`owner` or `member`);
  - `context.features`: recording, live streaming, transcription and dial-out set to false.
- Jitsi checks the signature, issuer, audience, expiry and room when a participant joins. A token for one room never opens another room.
- When the call ends (end-video, a new start, cancellation, or the prescription), the API ends the session, stops issuing tokens for it, notifies the participants (`VideoCallEnded`), and, when configured (section 8), asks Jitsi to close the room so nobody stays in it.

## 2. What you need

- A server for Jitsi, preferably hosted in Egypt: 4 vCPU, 8 GB RAM, a public IPv4 address, Ubuntu 22.04 or 24.04 or Debian 12. Two-person calls mostly run peer to peer, so the media load on the server is small.
- A second small server for the TURN server (1 to 2 vCPU, 2 GB RAM, a public IPv4 address), also preferably in Egypt. Running TURN on its own server keeps relay traffic away from Jitsi and lets it use port 443.
- Two DNS names pointing at those servers, for example `video.yourdomain.com` (Jitsi) and `turn.yourdomain.com` (TURN).
- Docker Engine and the Docker Compose plugin on the Jitsi server.

## 3. Firewall

Jitsi server (inbound):

| Port | Purpose |
|---|---|
| `80/tcp` | HTTP, redirects to HTTPS and serves Let's Encrypt challenges |
| `443/tcp` | HTTPS web app and signaling |
| `10000/udp` | Media through the Jitsi Videobridge |

Never publish prosody's HTTP ports (`5280`, `5281`) to the internet; the optional end-meeting endpoint (section 8) is reachable only from the API's private network.

TURN server (inbound):

| Port | Purpose |
|---|---|
| `3478/udp`, `3478/tcp` | STUN and TURN |
| `443/tcp` | TURN over TLS, for networks that allow only HTTPS |
| `49152-65535/udp` | Relayed media |

## 4. Install docker-jitsi-meet

On the Jitsi server:

```bash
git clone https://github.com/jitsi/docker-jitsi-meet
cd docker-jitsi-meet
git checkout $(git describe --tags --abbrev=0)   # latest stable release tag
cp env.example .env
./gen-passwords.sh                                # strong internal passwords; keeps a backup in .env.bak
mkdir -p ~/.jitsi-meet-cfg/{web,transcripts,prosody/config,prosody/prosody-plugins-custom,jicofo,jvb,jigasi,jibri}
```

## 5. Configure `.env` on the Jitsi server

Edit `docker-jitsi-meet/.env` and set (uncomment where needed):

```ini
# Public address and certificates
PUBLIC_URL=https://video.yourdomain.com
HTTP_PORT=80
HTTPS_PORT=443
ENABLE_LETSENCRYPT=1
LETSENCRYPT_DOMAIN=video.yourdomain.com
LETSENCRYPT_EMAIL=<operations-email>
JVB_ADVERTISE_IPS=<jitsi-server-public-ip>
TZ=Africa/Cairo

# Token authentication: only participants with a valid API-issued token can join
ENABLE_AUTH=1
AUTH_TYPE=jwt
ENABLE_GUESTS=0
JWT_APP_ID=healthcare-erp
JWT_APP_SECRET=<the same value as JITSI_APP_SECRET in the API>
JWT_ACCEPTED_ISSUERS=healthcare-erp
JWT_ACCEPTED_AUDIENCES=jitsi
JWT_ALLOW_EMPTY=0

# Consultation calls are never recorded, streamed or transcribed
ENABLE_RECORDING=0
ENABLE_TRANSCRIPTIONS=0

# TURN server from section 7 (used for peer-to-peer and for the videobridge)
TURN_CREDENTIALS=<the static-auth-secret from section 7>
TURN_HOST=turn.yourdomain.com
TURN_PORT=3478
TURN_TRANSPORT=udp,tcp
TURNS_HOST=turn.yourdomain.com
TURNS_PORT=443
```

Notes:
- Generate the shared secret once, for example with `openssl rand -hex 32` (at least 32 characters; the API refuses shorter secrets outside Development), and put the same value in both `JWT_APP_SECRET` here and `JITSI_APP_SECRET` in the API.
- `JWT_APP_ID` must equal `JITSI_APP_ID` in the API, and `JWT_ACCEPTED_AUDIENCES` must contain `JITSI_AUDIENCE` (default `jitsi`).
- The API sends `sub: "*"` by default, which Jitsi accepts for its own domain. To pin tokens to the XMPP domain instead, set `JITSI_SUBJECT` in the API to the value of `XMPP_DOMAIN` (default `meet.jitsi`).
- Do not deploy the Jibri (recording) or Jigasi (phone dial-in) services.
- Peer to peer: Jitsi Meet sends two-person calls peer to peer by default (and moves to the videobridge when a third person joins). Keep that default. With the TURN settings above, prosody announces your TURN server to the clients, so peer-to-peer calls that cannot connect directly are relayed through your own server instead of a public STUN or TURN service.
- Moderator role: Jitsi reads `context.user.moderator` and `affiliation` only when a token affiliation prosody module is installed (for example a community `token_affiliation` plugin copied into `~/.jitsi-meet-cfg/prosody/prosody-plugins-custom` and listed in `XMPP_MUC_MODULES`). Without such a module Jitsi makes the first participant who joins the moderator. Both participants still need valid tokens, so this affects only in-call controls (mute others, end for all), not who can join.

## 6. Start Jitsi

```bash
docker compose up -d
docker compose ps        # web, prosody, jicofo and jvb should be running
```

After any later change to `.env`, run `docker compose up -d --force-recreate`. If a changed value does not take effect, stop the stack, move the generated configuration directory (`CONFIG` in `.env`, default `~/.jitsi-meet-cfg`) aside, recreate the folders from section 4, and start again so it is regenerated.

## 7. TURN server (coturn)

On the TURN server:

```bash
sudo apt-get update
sudo apt-get install -y coturn certbot
sudo certbot certonly --standalone -d turn.yourdomain.com   # port 80 must be reachable during issuance
openssl rand -hex 32                                       # the static-auth-secret, used again as TURN_CREDENTIALS
```

`/etc/turnserver.conf`:

```ini
listening-port=3478
tls-listening-port=443
fingerprint
use-auth-secret
static-auth-secret=<the secret generated above>
realm=turn.yourdomain.com
server-name=turn.yourdomain.com
cert=/etc/letsencrypt/live/turn.yourdomain.com/fullchain.pem
pkey=/etc/letsencrypt/live/turn.yourdomain.com/privkey.pem
min-port=49152
max-port=65535
no-cli
no-multicast-peers
# Never relay into private or loopback networks
denied-peer-ip=0.0.0.0-0.255.255.255
denied-peer-ip=10.0.0.0-10.255.255.255
denied-peer-ip=127.0.0.0-127.255.255.255
denied-peer-ip=169.254.0.0-169.254.255.255
denied-peer-ip=172.16.0.0-172.31.255.255
denied-peer-ip=192.168.0.0-192.168.255.255
total-quota=200
```

coturn needs permission to bind port 443 and to read the certificate:

```bash
sudo setcap cap_net_bind_service=+ep /usr/bin/turnserver
sudo chgrp -R turnserver /etc/letsencrypt/live /etc/letsencrypt/archive
sudo chmod -R g+rx /etc/letsencrypt/live /etc/letsencrypt/archive
sudo sed -i 's/^#TURNSERVER_ENABLED=1/TURNSERVER_ENABLED=1/' /etc/default/coturn
sudo systemctl enable --now coturn
```

Add a certbot deploy hook that restarts coturn after renewal (`sudo systemctl restart coturn`). Then set `TURN_CREDENTIALS`, `TURN_HOST` and `TURNS_HOST` on the Jitsi server (section 5) and recreate the Jitsi stack.

## 8. Optional: close rooms from the API (end-meeting)

Without this step, an ended call still cannot be rejoined (no new token is issued, and issued tokens expire within the token lifetime), the participants receive `VideoCallEnded`, and Jitsi removes the room when the last participant leaves. With this step the API also closes the room on the Jitsi server, disconnecting anyone still connected.

Jitsi's prosody module `mod_muc_end_meeting` exposes `POST /end-meeting?conference=<room>@<muc-domain>` on prosody's HTTP port and accepts a short-lived RS256 system token whose public key it downloads from an ASAP key server. The token is not bound to a room, so the endpoint must stay on a private network.

1. Generate the system key pair (on an administrator machine):
   ```bash
   openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out end-meeting.pem
   openssl rsa -in end-meeting.pem -pubout -out end-meeting.pub.pem
   KEY_ID=healthcare-erp/end-meeting-1
   printf '%s' "$KEY_ID" | sha256sum      # file name of the public key, without the trailing "  -"
   ```
2. Serve `end-meeting.pub.pem` as `<sha256-hex>.pem` from a small internal web server reachable by prosody (for example an nginx container on the Jitsi Docker network). Only public keys go there.
3. Enable the module on the main XMPP host and point it at the key server. In docker-jitsi-meet add `muc_end_meeting` to `XMPP_MODULES` in `.env` and set the prosody option `prosody_password_public_key_repo_url` to the key server URL through the custom prosody configuration of your docker-jitsi-meet release (`~/.jitsi-meet-cfg/prosody/config`). The module accepts tokens whose issuer is the prosody app id (`JWT_APP_ID`), which matches the API default.
4. Make prosody's HTTP port (`5280`) reachable from the API only, for example by attaching the API container to the Jitsi Docker network or through a private network between the servers. Never publish it.
5. Configure the API:
   ```ini
   JITSI_END_MEETING_URL=http://prosody:5280/end-meeting
   JITSI_END_MEETING_MUC_DOMAIN=muc.meet.jitsi        # XMPP_MUC_DOMAIN on the Jitsi server
   JITSI_END_MEETING_KEY_ID=healthcare-erp/end-meeting-1
   JITSI_END_MEETING_PRIVATE_KEY=<end-meeting.pem with line breaks written as \n>
   ```
   To produce the single-line form: `awk '{printf "%s\\n", $0}' end-meeting.pem`. A mounted file works too: `Jitsi__EndMeeting__PrivateKeyPath=/run/secrets/end-meeting.pem`.

The API calls the endpoint after the end is committed, with a 5-second timeout. A failure is logged and never fails the consultant's request; a `404` (room already gone) counts as success.

Verify this step against the docker-jitsi-meet release you deploy: module and option names come from the Jitsi prosody plugins and can change between releases.

## 9. Connect the API

In the API's `.env` (see `.env.example`):

```ini
VIDEO_PROVIDER=Jitsi
VIDEO_SERVER_URL=https://video.yourdomain.com
VIDEO_TOKEN_LIFETIME_MINUTES=10
JITSI_APP_ID=healthcare-erp
JITSI_APP_SECRET=<the shared secret>
JITSI_AUDIENCE=jitsi
JITSI_SUBJECT=*
```

Restart the API. It refuses to start outside Development when the secret is missing or shorter than 32 characters, when `VIDEO_SERVER_URL` is not `https`, or when it is public `meet.jit.si`.

Instead of the shared secret, the API can sign participant tokens with RS256 (`Jitsi__PrivateKey` or `Jitsi__PrivateKeyPath`, plus `Jitsi__KeyId`) for a Jitsi server that verifies tokens through an ASAP key server (`JWT_ASAP_KEYSERVER`, public key served as `<sha256 hex of the key id>.pem`). Use one or the other, not both.

## 10. Verify

1. Open `https://video.yourdomain.com/test-room` in a browser without a token: Jitsi must refuse to let you in (authentication required). If it lets you in, token authentication is off; fix `.env` before going further.
2. In a test consultation, start the call as the consultant, then call `join-video` as the patient. Join both from two devices with the returned `serverUrl`, `roomName` and `token` (see `docs/API_Integration_Guide.md` section 6).
3. Call `join-video` with another patient's account: it must return `403 FORBIDDEN`. Call it after `end-video`: it must return `409 VIDEO_CALL_NOT_ACTIVE`.
4. Test from a phone on mobile data and from a network that allows only HTTPS, to confirm that the TURN relay works. The browser page `about:webrtc` (Firefox) or `chrome://webrtc-internals` (Chrome) shows whether a `relay` candidate was used.
5. Wait longer than the token lifetime after receiving a token, then try to join with it: Jitsi must refuse it.

## 11. Operations

- Rotating the shared secret: set the new value in `JWT_APP_SECRET` (Jitsi) and `JITSI_APP_SECRET` (API) and restart both. Tokens live only minutes, so a rotation affects only joins in that window; participants call `join-video` again.
- Keep docker-jitsi-meet on a current stable release and the host patched; renewals of the Let's Encrypt certificates are automatic on the Jitsi server and need the deploy hook on the TURN server.
- Jitsi keeps no recordings in this setup. Its logs contain room names and connection metadata, not clinical content; keep log retention short.
