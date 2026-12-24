
# Installation Guide

## Overview

ElectroStore provides an automated configuration generator that creates all necessary files for Docker deployment. This is the recommended installation method.

**Configuration Generator**: [https://vampi62.github.io/electrostore/docs/generator/](https://vampi62.github.io/electrostore/docs/generator/index.html)

## Quick Start

1. Open the [configuration generator](https://vampi62.github.io/electrostore/docs/generator/index.html)
2. Fill in the configuration options (see details below)
3. Click "Generate files"
4. Download the generated ZIP archive containing all configuration files
5. Extract the archive to your server
6. Run the setup script: `./setup.sh` (Linux/macOS) or `.\setup.ps1` (Windows)
7. Start the services: `docker-compose up -d`

## Configuration Generator Options

### URLs and CORS

**API URL**  
The public URL where your API will be accessible.
- Example: `http://localhost:5000` or `https://api.electrostore.com`
- Used for internal service communication and CORS configuration

**Frontend URL**  
The public URL where your web interface will be accessible.
- Example: `http://localhost:8080` or `https://electrostore.com`
- Automatically added to CORS allowed origins

**Other Allowed Origins (CORS)**  
Additional domains that should be allowed to access the API (one per line).
- Example: `https://mobile.electrostore.com`
- Useful for mobile apps or additional frontends

### Docker Image Version

Select the ElectroStore version to deploy:

- **latest**: Development version using images from the `main` branch (features under development)
- **local**: Build from source code on your machine (requires local repository clone)

### Reverse Proxy (Traefik)

**Use Traefik**  
Enable this option if you're using Traefik as a reverse proxy with Docker labels.

When enabled, configure:
- **Traefik Docker Network**: Docker network used by Traefik (default: `traefik`)
- **Entrypoint**: Traefik entrypoint (e.g., `web` for HTTP or `websecure` for HTTPS)
- **Middlewares**: Comma-separated list of middlewares (e.g., `redirect-https@file,compress@file`)
- **Enable TLS/HTTPS**: Automatically configure HTTPS with cert resolver
- **Cert Resolver**: Certificate resolver name configured in Traefik (e.g., `letsencrypt`)

When disabled, configure:
- **API Port**: Port to expose the API (default: `5000`)
- **Frontend Port**: Port to expose the web interface (default: `8080`)

### Database (MariaDB)

**Include MariaDB in Docker**  
Enable to deploy a containerized MariaDB instance. The database will be automatically configured with secure default values.

When disabled, configure external database:
- **Host**: Database server address
- **Port**: Database port (default: `3306`)
- **Database Name**: Name of the database
- **User**: Database username
- **Password**: Database password

### MQTT Broker (Mosquitto)

**Include Mosquitto in Docker**  
Enable to deploy a containerized MQTT broker for ESP module communication. The broker will be automatically configured with secure default values.

The generated `mosquitto.acl` file restricts every store (ESP) account to its own topics: a store can only read `electrostore/<mqtt_name_store>/leds` and write `electrostore/<mqtt_name_store>/status`. It cannot subscribe to `#`, read the other stores' topics or publish anywhere else. The service account used by the API and the Worker is limited to publishing `electrostore/+/leds` and reading `electrostore/+/status`.

TLS is optional and only matters when MQTT leaves your local network:
- **Without Traefik/TLS**: Mosquitto listens in plain text on port `1883`. Keep it on your local network.
- **With Traefik + TLS**: the generator adds a Traefik TCP router (`HostSNI`) on the **MQTT TCP entrypoint** (default `mqtts`) using the same cert resolver as the web services. Traefik terminates TLS and the certificate is obtained and renewed automatically, so nothing has to be uploaded on the ESP. Port `1883` is then no longer published on the host. You must:
  1. declare the TCP entrypoint in Traefik's static configuration, e.g. `--entrypoints.mqtts.address=:8883`,
  2. create a DNS record for the **public MQTT domain** (default `mqtt.<frontend domain>`),
  3. enable TLS in the ESP MQTT settings and use that domain and port `8883` (see [LedStorage](02_storeLed.md)).

When disabled, configure external MQTT broker:
- **Host**: MQTT broker address
- **Port**: MQTT broker port (default: `1883`, `8883` for TLS)
- **User**: MQTT username
- **Password**: MQTT password
- **Use TLS**: enable when the API/Worker reach the broker through an untrusted network (for example the Traefik TCP/TLS router above, when the API and the broker are not on the same Docker network). The server certificate is verified against the system trust store.

> **Upgrading an existing installation:** your current `mosquitto.conf` has no ACL, so every authenticated account can still read and write every topic. To enable the restriction, generate `mosquitto.acl` with the generator (or copy the rules below), place it in `config/mosquitto/`, add `acl_file /mosquitto/config/mosquitto.acl` to `mosquitto.conf`, mount it in the `mqtt` service (`./config/mosquitto/mosquitto.acl:/mosquitto/config/mosquitto.acl:ro`) and restart Mosquitto. Also make sure `Jwt:Key` has at least 32 characters, and rename stores whose MQTT name contains characters other than letters, digits, `.`, `_` and `-` (the API now rejects them).

> For an external broker you manage yourself, apply the same rules in its configuration (`acl_file`):
> ```
> user <service-user>
> topic write electrostore/+/leds
> topic write electrostore/+/update
> topic read electrostore/+/status
>
> pattern read electrostore/%u/leds
> pattern read electrostore/%u/update
> pattern write electrostore/%u/status
> ```
> The username of a store account is its **MQTT name** (`mqtt_name_store`), which may only contain letters, digits, `.`, `_` and `-`.

### File Storage (S3)

**Enable S3 storage**  
Enable to store images and documents in S3-compatible storage. When disabled, files are stored in a local Docker volume.

**Use integrated Garage S3**  
Enable to deploy a containerized Garage S3 instance. Two separate buckets will be automatically created: one for the API service and one for the IA service, each with its own access keys.

Configure bucket names:
- **API Bucket Name**: Bucket for API files (default: `electrostore-api`)

When using external S3 service (AWS, MinIO, etc.), configure separately for API services:
- **Endpoint**: S3 endpoint URL
- **Access Key**: S3 access key ID
- **Secret Key**: S3 secret access key
- **Bucket**: Bucket name
- **Region**: S3 region (e.g., `us-east-1`)
- **Use HTTPS**: Enable secure connection

### Notifications

#### Email Service (SMTP)

**Enable email sending**  
Enable to send email notifications and password reset emails.

Configure:
- **SMTP Host**: SMTP server address (e.g., `smtp.gmail.com`)
- **SMTP Port**: SMTP server port (default: `587`)
- **SMTP User**: SMTP username
- **SMTP Password**: SMTP password
- **"From" Address**: Sender email address (e.g., `noreply@electrostore.com`)

#### Web Push Notifications (VAPID)

**Enable Web Push Notifications**  
Enable browser push notifications for the Progressive Web App (PWA).

Generate VAPID keys with: `npx web-push generate-vapid-keys`

Configure:
- **Subject**: Contact address (mailto: or https:) identifying the application owner
- **VAPID Public Key**: Public key from `web-push` output (also set as `VITE_VAPID_PUBLIC_KEY` in frontend)
- **VAPID Private Key**: Private key (keep secret, server-side only)

### Secrets Management (HashiCorp Vault)

**Use HashiCorp Vault**  
Enable to retrieve secrets from Vault instead of storing them in plain text.

Configure:
- **Vault URL**: Vault server address (default: `http://vault:8200`)
- **Vault Token**: Token with appropriate permissions
- **Secrets Path**: Path in Vault where secrets are stored (default: `electrostore`)
- **Mount Point**: Mount point of the KV secrets engine (default: `secret`)
- **Vault Container Name**: Docker container name (default: `vault`)

### Internal Service Security (mTLS)

**Enable mutual TLS between the backend services** (off by default)  
Encrypts and authenticates the internal traffic: the gRPC calls of CRON, NOTIF and WORKER to the API (port `5001`) and the Kafka connections of all four services. Each service presents its own certificate, issued by a private CA, and only accepts peers whose certificate comes from that CA.

Leave it off when the whole stack runs on a single Docker host: the `electrostore` network never leaves the machine. Enable it when the services are spread over several hosts (Swarm, Kubernetes, Podman on several machines) or share a network with other applications.

What it does not cover:
- the public REST API and the frontend: they stay behind your reverse proxy (Traefik or other), which keeps handling their HTTPS certificates;
- MQTT: it has its own TLS option (see [MQTT Broker](#mqtt-broker-mosquitto));
- the `/health` endpoints on port `5000`: they stay in plain HTTP so that the Docker / Kubernetes health checks and the API status page keep working without a client certificate. They only return a status string.

#### What the generator changes

- `generate-mtls-certs.sh` is added to the files. `setup.sh` / `setup.ps1` run it first, in a temporary container (the Kafka image already includes OpenSSL), and it writes to `config/certs/`:

  | Folder | Content | Mounted in |
  |---|---|---|
  | `ca/` | `ca.crt`, `ca.key`: the private CA | never: keep `ca.key` safe |
  | `api/`, `cron/`, `notif/`, `worker/` | `ca.crt`, `tls.crt`, `tls.key` | `/app/certs` of the service (read-only) |
  | `kafka/` | the same, plus `keystore.pem` (`tls.key` + `tls.crt`) | `/etc/kafka/certs` of the broker (read-only) |

  Each folder is owned by the user of its container (`3216` for the ElectroStore images, `1000` for `apache/kafka`), with `0600` permissions. Running the script again keeps the CA and the certificates that are still valid for it.
- The `Mtls` section of each `appsettings.json` is enabled, the API's `Kestrel:Endpoints:Grpc:Url` becomes `https://0.0.0.0:5001` and `ApiServiceGrpcUrl` becomes `https://electrostoreAPI:5001` in CRON, NOTIF and WORKER.
- Kafka gets an `MTLS` listener on port `9092` that requires a client certificate. Its controller and a `LOCAL` listener (`127.0.0.1:9094`, used by the health check and the topic creation of `setup.sh`) only listen on the container's loopback, so nothing is reachable in plain text from the network.

#### Configuration reference

| Key | Service | Default | Description |
|---|---|---|---|
| `Mtls:Enable` | all | `false` | Turns mTLS on for gRPC and Kafka |
| `Mtls:CaCertPath` | all | `/app/certs/ca.crt` | PEM CA bundle the peers' certificates must be issued by (several CAs allowed, e.g. during a CA rotation) |
| `Mtls:CertPath` / `Mtls:KeyPath` | all | `/app/certs/tls.crt` / `/app/certs/tls.key` | Certificate and private key (PEM) of the service |
| `Mtls:AllowedClientNames` | API | `electrostore-cron`, `electrostore-notif`, `electrostore-worker` | Common names or DNS names of the client certificates accepted on the gRPC endpoint. Empty: any certificate of the CA |
| `Kestrel:Endpoints:Grpc:Url` | API | `http://0.0.0.0:5001` | Must be `https://` when mTLS is on (the API refuses to start otherwise) |
| `ApiServiceGrpcUrl` | CRON, NOTIF, WORKER | `http://electrostoreAPI:5001` | Must be `https://` when mTLS is on. Its host name must be in the API certificate |

`Kafka:BootstrapServers` is unchanged (`kafka:9092`): its host name must be in the Kafka certificate. At startup each service logs its certificate's expiry date, with a warning in the last 30 days. A missing or unreadable file stops the service with the name of the setting in the error.

#### Certificates

`generate-mtls-certs.sh` (POSIX shell, OpenSSL 1.1.1 or later) creates ECDSA P-256 certificates. The CA is valid 10 years, the service certificates 825 days, and every certificate can be used both as a server and as a client. Default names:

| Certificate | Common name | DNS names |
|---|---|---|
| API | `electrostore-api` | `electrostoreAPI`, `api`, `electrostore-api`, `localhost` (+ `API_EXTRA_SANS`) |
| Kafka | `electrostore-kafka` | `kafka`, `electrostore-kafka`, `localhost` (+ `KAFKA_EXTRA_SANS`) |
| CRON / NOTIF / WORKER | `electrostore-cron` / `-notif` / `-worker` | the service names |

Environment variables of the script: `RENEW=1` (issue new service certificates with the existing CA), `CA_DAYS`, `CERT_DAYS`, `API_EXTRA_SANS` / `KAFKA_EXTRA_SANS` (e.g. `DNS:electrostore-api.electrostore.svc.cluster.local`), `SERVICE_UID` / `KAFKA_UID` (folder owners).

**Renewal**: run the certificate step of `setup.sh` again with `-e RENEW=1` added to the `docker run` command, then restart the services (`docker compose restart`): the certificates are read at startup.

**Using your own CA** (cert-manager, Vault PKI, step-ca...): any PEM certificate works if it is issued by a CA listed in `ca.crt`, has the `serverAuth` and `clientAuth` extended key usages, and has the right names: the API and Kafka certificates must contain the host names used to reach them, and the client certificates a common name or DNS name listed in `Mtls:AllowedClientNames`.

#### Container platforms

The services only read three PEM files, so the certificates can be provided by any platform:

- **Docker Compose / Podman**: the generated `docker-compose.yml` bind-mounts `config/certs/<service>` (also works with `podman compose`; with rootless Podman the owner change of the script is mapped to the same sub-UIDs as the containers).
- **Docker Swarm**: create one secret per file and give it to the right user, then point the `Mtls` paths at `/run/secrets/...`:
  ```yaml
  secrets:
    api_ca: { file: ./config/certs/api/ca.crt }
    api_cert: { file: ./config/certs/api/tls.crt }
    api_key: { file: ./config/certs/api/tls.key }
  services:
    api:
      secrets:
        - { source: api_ca, target: api_ca.crt, uid: "3216", mode: 0400 }
        - { source: api_cert, target: api_tls.crt, uid: "3216", mode: 0400 }
        - { source: api_key, target: api_tls.key, uid: "3216", mode: 0400 }
  # appsettings.json: "Mtls": { "Enable": true, "CaCertPath": "/run/secrets/api_ca.crt", "CertPath": "/run/secrets/api_tls.crt", "KeyPath": "/run/secrets/api_tls.key" }
  ```
- **Kubernetes / k3s**: run `./generate-mtls-certs.sh` with a local OpenSSL (add the in-cluster names with `API_EXTRA_SANS` / `KAFKA_EXTRA_SANS`), then create one secret per service and mount it on `/app/certs`:
  ```bash
  kubectl create secret generic electrostore-api-mtls \
    --from-file=config/certs/api/ca.crt --from-file=config/certs/api/tls.crt --from-file=config/certs/api/tls.key
  ```
  ```yaml
  spec:
    securityContext:
      fsGroup: 3216            # lets the container user read the secret files
    containers:
      - name: api
        volumeMounts:
          - { name: mtls, mountPath: /app/certs, readOnly: true }
    volumes:
      - name: mtls
        secret: { secretName: electrostore-api-mtls, defaultMode: 0440 }
  ```
  A cert-manager `Certificate` (CA issuer, `usages: [digital signature, server auth, client auth]`, `privateKey: {algorithm: ECDSA, encoding: PKCS8}`) produces a secret with exactly these three keys. For a Kafka broker deployed with the same layout, `additionalOutputFormats: [{type: CombinedPEM}]` gives the `keystore.pem` equivalent (`tls-combined.pem`). With a managed Kafka (Strimzi...), keep its broker configuration and only make `Mtls:CaCertPath` contain its cluster CA.

### JWT Configuration

Configure JSON Web Token authentication:
- **JWT Secret Key**: Random secret key of **at least 32 characters** (click "Generate" for a secure key). The API refuses to start with a shorter key
- **Issuer**: Token issuer identifier (default: `ElectroStoreAPI`)
- **Audience**: Token audience identifier (default: `ElectroStoreClient`)
- **Validity Duration**: Token validity in days (default: `1`)

### OAuth Configuration

**Add OAuth provider**  
Configure Single Sign-On (SSO) authentication providers (e.g., Google, GitHub, Authentik).

For each provider, configure:
- **Provider Name**: Internal identifier
- **Client ID**: OAuth client ID from provider
- **Client Secret**: OAuth client secret
- **Authority**: OAuth authorization URL
- **Redirect URI**: Callback URL (format: `{frontend-url}/auth/callback`)
- **Scope**: Requested OAuth scopes (e.g., `openid profile email`)
- **Display Name**: Name shown to users
- **Icon URL**: Provider logo URL
- **Group Mapping**: Map OAuth groups to ElectroStore roles (User, Moderator, Admin)

**Login and sign up** (`Auth` section of the API `appsettings.json`)

- **Enable password login** (`Auth:EnablePasswordLogin`, default `true`): uncheck to only allow the SSO login. The login form and the forgot/reset password pages are then disabled, in the API and in the frontend. This option is ignored (the password login stays enabled) when no OAuth provider is configured.
- **Enable sign up** (`Auth:EnableSignUp`, default `true`): uncheck to disable the public registration. `POST /api/user` then requires an authenticated admin, who creates accounts manually.

Both states are returned by `GET /api/config` (`password_login_enabled`, `sign_up_enabled`) so the frontend can hide the matching buttons and pages.

## Generated Files

The generator creates:

- **docker-compose.yml**: Complete Docker Compose configuration
- **config/api/appsettings.json**: API service configuration
- **config/notif/appsettings.json**: Notification service configuration
- **config/cron/appsettings.json**: CRON service configuration
- **config/worker/appsettings.json**: WORKER service configuration
- **.env**: Environment variables for Docker Compose
- **setup.sh** / **setup.ps1**: Automated setup script for Linux/macOS or Windows
- **config/garage/garage.toml**: Garage S3 configuration (if enabled)
- **config/mosquitto/mosquitto.conf**: Mosquitto MQTT configuration (if enabled)
- **config/mosquitto/mosquitto.passwd**: Mosquitto password file (if enabled)
- **config/mosquitto/mosquitto.acl**: Mosquitto access control list, limits each store to its own topics (if enabled)
- **generate-mtls-certs.sh**: creates the private CA and the internal services' certificates in `config/certs/` (if mTLS is enabled, run by the setup scripts)

## Deployment

### Linux / macOS

```bash
# Extract the generated archive
unzip electrostore-config.zip
cd electrostore-config

# Make the setup script executable
chmod +x setup.sh

# Run the setup script (configures Garage S3 and MQTT if enabled)
./setup.sh
```

### Windows (PowerShell)

```powershell
# Extract the generated archive
Expand-Archive electrostore-config.zip
cd electrostore-config

# Run the setup script (configures Garage S3 and MQTT if enabled)
.\setup.ps1

# Start all services
docker-compose up -d
```

## First Login

After deployment, access the web interface at your configured frontend URL (e.g., `http://localhost:8080`).

**Default credentials:**
- **Username**: `admin@localhost.local`
- **Password**: `Admin@1234`

**Important**: Change the administrator password immediately after first login.

## Troubleshooting

### Check service status

```bash
docker-compose ps
```

### View service logs

```bash
# All services
docker-compose logs -f

# Specific service
docker-compose logs -f electrostoreAPI
```

### Restart services

```bash
docker-compose restart
```

### Rebuild services (for local version)

```bash
docker-compose up -d --build
```