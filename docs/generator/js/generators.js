// Generate docker-compose.yml file
function generateDockerCompose(config) {
    const isLegacy = isLegacyVersion(config.appVersion);
    
    let compose = `# docker-compose.yml for ElectroStore
# This file uses environment variables defined in the .env file
# To use this file, create a .env file at the project root
# Default values are provided with the syntax \${VAR:-default_value}

services:`;

    // API Backend
    if (config.appVersion === 'local') {
        compose += `
  api:${generateLocalImage(config, 'api')}`;
    } else {
        compose += `
  api:
    image: ghcr.io/vampi62/electrostore/api:\${API_VERSION:-latest}`;
    }
    compose += `
    container_name: electrostore-api
    cap_add:
      - CHOWN
    cap_drop:
      - ALL
    read_only: true
    security_opt:
      - no-new-privileges:true
    tmpfs:
      - /tmp
    deploy:
      resources:
        limits:
          cpus: '2.0'
          memory: 1G`;
    
    if (config.useTraefik) {
        const apiRule = generateTraefikRule(config.apiUrlObj);
        const entrypoint = config.traefik.tlsEnable ? config.traefik.tlsEntrypoint : config.traefik.entrypoint;
        
        compose += `
    labels:
      - "traefik.enable=true"
      - "traefik.http.routers.electrostoreapi.rule=${apiRule}"
      - "traefik.http.routers.electrostoreapi.entrypoints=${entrypoint}"
      - "traefik.http.services.electrostoreapi.loadbalancer.server.port=5000"`;
      
        if (config.traefik.middlewares) {
            compose += `
      - "traefik.http.routers.electrostoreapi.middlewares=${config.traefik.middlewares}"`;
        }
        
        if (config.traefik.tlsEnable) {
            compose += `
      - "traefik.http.routers.electrostoreapi.tls.certresolver=${config.traefik.certResolver}"`;
        }
    } else {
        compose += `
    ports:
      - "\${API_PORT:-${config.apiPort}}:5000"`;
    }
    
    compose += `
    environment:
      - ASPNETCORE_ENVIRONMENT=\${ENVIRONMENT:-Production}`;

    // Build depends_on section
    const apiDependencies = [];
    if (!isLegacy) {
        apiDependencies.push('kafka:\n        condition: service_healthy');
    }
    if (config.useMariaDB) {
        apiDependencies.push('mariadb:\n        condition: service_healthy');
    }
    if (config.useMQTT) {
        apiDependencies.push('mqtt:\n        condition: service_started');
    }
    if (config.enableS3 && config.useS3) {
        apiDependencies.push('garage:\n        condition: service_healthy');
    }
    
    if (apiDependencies.length > 0) {
        compose += `
    depends_on:
      ${apiDependencies.join('\n      ')}`;
    }
    
    compose += `
    volumes:
      - ./config/api/appsettings.json:/app/config/appsettings.json:ro`;
    if (isMtlsEnabled(config)) {
        compose += `\n      - ./config/certs/api:/app/certs:ro`;
    }
    
    if (!config.enableS3) {
        compose += `\n      - api-wwwroot:/app/wwwroot`;
    }
    
    compose += `
    networks:
      electrostore:
        aliases:
          - electrostoreAPI`;
    
    if (config.useTraefik) {
        compose += `\n      ${config.traefik.network}:`;
    }
    
    compose += `
    restart: unless-stopped
`;

    // Frontend
    if (config.appVersion === 'local') {
        compose += `
  frontend:${generateLocalImage(config, 'frontend')}`;
    } else {
        compose += `
  frontend:
    image: ghcr.io/vampi62/electrostore/front:\${FRONTEND_VERSION:-latest}`;
    }
    compose += `
    container_name: electrostore-frontend
    cap_drop:
      - ALL
    read_only: true
    security_opt:
      - no-new-privileges:true
    tmpfs:
      - /tmp:uid=3216,gid=3216
    deploy:
      resources:
        limits:
          cpus: '2.0'
          memory: 1G
    environment:
      - VUE_API_URL=${config.apiUrlObj.toString()}`;
    if (config.enableVapid && config.vapid) {
        compose += `
      - VUE_VAPID_PUBLIC_KEY=${config.vapid.publicKey}`;
    }
      
    
    if (config.useTraefik) {
        const frontendRule = generateTraefikRule(config.frontUrlObj);
        const entrypoint = config.traefik.tlsEnable ? config.traefik.tlsEntrypoint : config.traefik.entrypoint;
        
        compose += `
    labels:
      - "traefik.enable=true"
      - "traefik.http.routers.electrostorefront.rule=${frontendRule}"
      - "traefik.http.routers.electrostorefront.entrypoints=${entrypoint}"
      - "traefik.http.services.electrostorefront.loadbalancer.server.port=80"`;
      
        if (config.traefik.middlewares) {
            compose += `
      - "traefik.http.routers.electrostorefront.middlewares=${config.traefik.middlewares}"`;
        }
        
        if (config.traefik.tlsEnable) {
            compose += `
      - "traefik.http.routers.electrostorefront.tls=true"
      - "traefik.http.routers.electrostorefront.tls.certresolver=${config.traefik.certResolver}"`;
        }
    } else {
        compose += `
    ports:
      - "\${FRONTEND_PORT:-${config.frontendPort}}:80"`;
    }
    
    compose += `
    depends_on:
      - api
    networks:
      - electrostore`;
    
    if (config.useTraefik) {
        compose += `\n      - ${config.traefik.network}`;
    }
    
    compose += `
    restart: unless-stopped
`;

    // NOTIF Service (only for modern versions)
    if (!isLegacy) {
        if (config.appVersion === 'local') {
            compose += `
  notif:${generateLocalImage(config, 'notif')}`;
        } else {
            compose += `
  notif:
    image: ghcr.io/vampi62/electrostore/notif:\${NOTIF_VERSION:-latest}`;
        }
        compose += `
    container_name: electrostore-notif
    cap_add:
      - CHOWN
    cap_drop:
      - ALL
    security_opt:
      - no-new-privileges:true
    read_only: true
    tmpfs:
      - /tmp
    deploy:
      resources:
        limits:
          cpus: '1.0'
          memory: 512M
    depends_on:
      kafka:
        condition: service_healthy
      api:
        condition: service_healthy
    volumes:
      - ./config/notif/appsettings.json:/app/config/appsettings.json:ro${isMtlsEnabled(config) ? `
      - ./config/certs/notif:/app/certs:ro` : ''}
    networks:
      electrostore:
        aliases:
          - electrostoreNOTIF
    restart: unless-stopped
`;
    }

    // CRON Service (only for modern versions)
    if (!isLegacy) {
        if (config.appVersion === 'local') {
            compose += `
  cron:${generateLocalImage(config, 'cron')}`;
        } else {
            compose += `
  cron:
    image: ghcr.io/vampi62/electrostore/cron:\${CRON_VERSION:-latest}`;
        }
        compose += `
    container_name: electrostore-cron
    cap_add:
      - CHOWN
    cap_drop:
      - ALL
    security_opt:
      - no-new-privileges:true
    read_only: true
    tmpfs:
      - /tmp
    deploy:
      resources:
        limits:
          cpus: '1.0'
          memory: 256M
    depends_on:
      kafka:
        condition: service_healthy
      api:
        condition: service_healthy
    volumes:
      - ./config/cron/appsettings.json:/app/config/appsettings.json:ro${isMtlsEnabled(config) ? `
      - ./config/certs/cron:/app/certs:ro` : ''}
    networks:
      electrostore:
        aliases:
          - electrostoreCRON
    restart: unless-stopped
`;
    }

    // WORKER Service (only for modern versions)
    if (!isLegacy) {
        if (config.appVersion === 'local') {
            compose += `
  worker:${generateLocalImage(config, 'worker')}`;
        } else {
            compose += `
  worker:
    image: ghcr.io/vampi62/electrostore/worker:\${WORKER_VERSION:-latest}`;
        }
        compose += `
    container_name: electrostore-worker
    cap_add:
      - CHOWN
    cap_drop:
      - ALL
    security_opt:
      - no-new-privileges:true
    read_only: true
    tmpfs:
      - /tmp
    deploy:
      resources:
        limits:
          cpus: '1.0'
          memory: 256M`;

        compose += `
    depends_on:
      kafka:
        condition: service_healthy
      api:
        condition: service_healthy`;

        if (config.useMQTT) compose += `\n      mqtt:\n        condition: service_started`;

        compose += `
    volumes:
      - ./config/worker/appsettings.json:/app/config/appsettings.json:ro${isMtlsEnabled(config) ? `
      - ./config/certs/worker:/app/certs:ro` : ''}
      - /var/run/docker.sock:/var/run/docker.sock
    networks:
      electrostore:
        aliases:
          - electrostoreWORKER
    restart: unless-stopped
`;
    }

    // MariaDB
    if (config.useMariaDB) {
        compose += `
  mariadb:
    image: mariadb:\${MARIADB_VERSION:-11.7.2}
    container_name: electrostore-mariadb
    environment:
      - MYSQL_ROOT_PASSWORD=\${MARIADB_ROOT_PASSWORD:-changeme_root_password}
      - MYSQL_DATABASE=\${MARIADB_DATABASE:-electrostore_db}
      - MYSQL_USER=\${MARIADB_USER:-electrostore_user}
      - MYSQL_PASSWORD=\${MARIADB_PASSWORD:-changeme_password}
    volumes:
      - mariadb-data:/var/lib/mysql
    networks:
      - electrostore
    restart: unless-stopped
    healthcheck:
      test: ["CMD", "healthcheck.sh", "--connect", "--innodb_initialized"]
      interval: 30s
      timeout: 10s
      retries: 3
      start_period: 15s
`;
    }

    // MQTT
    if (config.useMQTT) {
        compose += `
  mqtt:
    image: eclipse-mosquitto:\${MQTT_VERSION:-2.0.20}
    container_name: electrostore-mqtt`;
        if (isMqttBehindTraefikTls(config)) {
            // Traefik terminates TLS (certificate issued automatically by the cert resolver) and forwards plain MQTT
            // to Mosquitto over the Docker network: the plain port 1883 is not published on the host.
            compose += `
    labels:
      - "traefik.enable=true"
      - "traefik.docker.network=${config.traefik.network}"
      - "traefik.tcp.routers.electrostoremqtt.rule=HostSNI(\`${getMqttPublicHost(config)}\`)"
      - "traefik.tcp.routers.electrostoremqtt.entrypoints=${config.mqtt.traefikEntrypoint}"
      - "traefik.tcp.routers.electrostoremqtt.tls=true"
      - "traefik.tcp.routers.electrostoremqtt.tls.certresolver=${config.traefik.certResolver}"
      - "traefik.tcp.services.electrostoremqtt.loadbalancer.server.port=1883"`;
        } else {
            compose += `
    ports:
      - "1883:1883"`;
        }
        compose += `
    volumes:
      - ./config/mosquitto/mosquitto.conf:/mosquitto/config/mosquitto.conf:ro
      - ./config/mosquitto/mosquitto.acl:/mosquitto/config/mosquitto.acl:ro
      - ./config/mosquitto/mosquitto.passwd:/mosquitto/config/mosquitto.passwd
      - mqtt-data:/mosquitto/data
      - mqtt-logs:/mosquitto/log
    networks:
      - electrostore`;
        if (isMqttBehindTraefikTls(config)) {
            compose += `\n      - ${config.traefik.network}`;
        }
        compose += `
    restart: unless-stopped
`;
    }

    // S3 Garage
    if (config.enableS3 && config.useS3) {
        compose += `
  garage:
    image: dxflrs/garage:\${GARAGE_VERSION:-v2.0.0}
    container_name: electrostore-garage
    ports:
      - "3900:3900"
      - "3901:3901"
      - "3902:3902"
      - "3903:3903"
    volumes:
      - ./config/garage/garage.toml:/etc/garage.toml:ro
      - garage-data:/data
      - garage-meta:/meta
    networks:
      - electrostore
    restart: unless-stopped
    healthcheck:
      test: ["CMD", "/garage", "-c", "/etc/garage.toml", "status"]
      interval: 30s
      timeout: 10s
      retries: 3
      start_period: 15s
`;
    }

    // Kafka (only for modern versions)
    if (!isLegacy) {
        compose += `
  kafka:
    image: apache/kafka:\${KAFKA_VERSION:-4.2.1}
    container_name: electrostore-kafka
    environment:
      - KAFKA_NODE_ID=1
      - KAFKA_PROCESS_ROLES=broker,controller`;
        if (isMtlsEnabled(config)) {
            // The services connect to the "MTLS" listener (TLS + client certificate issued by the private CA).
            // The listener is deliberately not named "SSL": the image's startup script would then require JKS
            // keystores with passwords, while these PEM files are the same format as the other services' ones.
            // CONTROLLER and LOCAL (used by the healthcheck and the topic creation of setup.sh) only listen on the
            // container's loopback, so nothing is reachable in plain text from the network.
            compose += `
      - KAFKA_LISTENERS=MTLS://:9092,LOCAL://127.0.0.1:9094,CONTROLLER://127.0.0.1:9093
      - KAFKA_ADVERTISED_LISTENERS=MTLS://kafka:9092,LOCAL://127.0.0.1:9094
      - KAFKA_CONTROLLER_LISTENER_NAMES=CONTROLLER
      - KAFKA_INTER_BROKER_LISTENER_NAME=LOCAL
      - KAFKA_LISTENER_SECURITY_PROTOCOL_MAP=CONTROLLER:PLAINTEXT,LOCAL:PLAINTEXT,MTLS:SSL
      - KAFKA_CONTROLLER_QUORUM_VOTERS=1@127.0.0.1:9093
      - KAFKA_LISTENER_NAME_MTLS_SSL_CLIENT_AUTH=required
      - KAFKA_LISTENER_NAME_MTLS_SSL_KEYSTORE_TYPE=PEM
      - KAFKA_LISTENER_NAME_MTLS_SSL_KEYSTORE_LOCATION=/etc/kafka/certs/keystore.pem
      - KAFKA_LISTENER_NAME_MTLS_SSL_TRUSTSTORE_TYPE=PEM
      - KAFKA_LISTENER_NAME_MTLS_SSL_TRUSTSTORE_LOCATION=/etc/kafka/certs/ca.crt`;
        } else {
            compose += `
      - KAFKA_LISTENERS=PLAINTEXT://:9092,CONTROLLER://:9093
      - KAFKA_ADVERTISED_LISTENERS=PLAINTEXT://kafka:9092
      - KAFKA_CONTROLLER_LISTENER_NAMES=CONTROLLER
      - KAFKA_LISTENER_SECURITY_PROTOCOL_MAP=CONTROLLER:PLAINTEXT,PLAINTEXT:PLAINTEXT
      - KAFKA_CONTROLLER_QUORUM_VOTERS=1@kafka:9093`;
        }
        compose += `
      - KAFKA_OFFSETS_TOPIC_REPLICATION_FACTOR=1
      - KAFKA_TRANSACTION_STATE_LOG_REPLICATION_FACTOR=1
      - KAFKA_TRANSACTION_STATE_LOG_MIN_ISR=1
      - KAFKA_GROUP_INITIAL_REBALANCE_DELAY_MS=0
      - KAFKA_NUM_PARTITIONS=3
      - KAFKA_AUTO_CREATE_TOPICS_ENABLE=true
    volumes:
      - kafka-data:/var/lib/kafka/data
      - kafka-config:/mnt/shared/config
      - kafka-secrets:/etc/kafka/secrets${isMtlsEnabled(config) ? `
      - ./config/certs/kafka:/etc/kafka/certs:ro` : ''}
    networks:
      - electrostore
    restart: unless-stopped
    healthcheck:
      test: ["CMD-SHELL", "/opt/kafka/bin/kafka-broker-api-versions.sh --bootstrap-server ${getKafkaAdminBootstrap(config)} || exit 1"]
      interval: 30s
      timeout: 10s
      retries: 3
      start_period: 15s
`;
    }

    // Networks et Volumes
    compose += `
networks:
  electrostore:
    driver: bridge`;
    
    if (config.useTraefik) {
        compose += `
  ${config.traefik.network}:
    external: true`;
    }

    compose += `
volumes:`;

    if (!isLegacy) {
        compose += `
  kafka-data:
  kafka-config:
  kafka-secrets:`;
    }

    if (!config.enableS3) compose += `\n  api-wwwroot:`;
    if (config.useMariaDB) compose += `\n  mariadb-data:`;
    if (config.useMQTT) compose += `\n  mqtt-data:\n  mqtt-logs:`;
    if (config.enableS3 && config.useS3) compose += `\n  garage-data:\n  garage-meta:`;

    return compose;
}

// Image of each service in local mode: name prefix/suffix and .env variables
const LOCAL_SERVICES = {
    api: { image: 'api', folder: 'electrostoreAPI', env: 'API' },
    frontend: { image: 'front', folder: 'electrostoreFRONT', env: 'FRONTEND' },
    notif: { image: 'notif', folder: 'electrostoreNOTIF', env: 'NOTIF' },
    cron: { image: 'cron', folder: 'electrostoreCRON', env: 'CRON' },
    worker: { image: 'worker', folder: 'electrostoreWORKER', env: 'WORKER' }
};

function getLocalImageName(config, service) {
    return `${config.local.imagePrefix}/${LOCAL_SERVICES[service].image}`;
}

// Full "name:tag" of every local image
function getLocalImageReferences(config) {
    return Object.keys(LOCAL_SERVICES).map(service => `${getLocalImageName(config, service)}:${config.local.imageTag}`);
}

// "image" (+ "build" when built from source) lines of a service in local mode.
// pull_policy: never: these names only exist on this host, they must not be fetched from a registry.
function generateLocalImage(config, service) {
    const { folder, env } = LOCAL_SERVICES[service];
    let lines = `
    image: \${${env}_IMAGE:-${getLocalImageName(config, service)}}:\${${env}_VERSION:-${config.local.imageTag}}
    pull_policy: never`;
    if (config.local.build) {
        lines += `
    build:
      context: ./electrostore/${folder}
      dockerfile: Dockerfile`;
    }
    return lines;
}

// Generate appsettings.json for API service
function generateApiAppsettings(config) {
    const isLegacy = isLegacyVersion(config.appVersion);

    const settings = {
        "Logging": {
            "LogLevel": {
                "Default": "Information",
                "Microsoft.AspNetCore": "Warning"
            }
        },
        "Kestrel": {
            "Endpoints": {
                "Grpc": {
                    // https once mTLS is enabled: the API then requires a client certificate on this endpoint only
                    "Url": isMtlsEnabled(config) ? "https://0.0.0.0:5001" : "http://0.0.0.0:5001",
                    "Protocols": "Http2"
                },
                "Http": {
                    "Url": "http://0.0.0.0:5000",
                    "Protocols": "Http1"
                }
            }
        },
        "AllowedHosts": "*",
        "Startup": {
            "MaxRetryAttempts": 10,
            "RetryDelaySeconds": 5
        }
    };

    let connectionString;
    if (config.useMariaDB) {
        connectionString = `Server=mariadb;Port=3306;Database=${config.mariadb.database};User=${config.mariadb.user};Password=${config.useVault ? '{{vault:mariadb_password}}' : config.mariadb.password};`;
    } else {
        const db = config.mariadbExternal;
        connectionString = `Server=${db.host};Port=${db.port};Database=${db.database};User=${db.user};Password=${config.useVault ? '{{vault:mariadb_password}}' : db.password};`;
    }

    settings.ConnectionStrings = {
        "DefaultConnection": connectionString
    };

    if (config.useMQTT) {
        settings.MQTT = {
            "Server": "electrostore-mqtt",
            "Port": 1883,
            "Tls": false,
            "Username": config.mqtt.user,
            "Password": config.useVault ? "{{vault:mqtt_password}}" : config.mqtt.password,
            "ContainerName": "electrostore-mqtt",
            "ClientId": "electrostore-api"
        };
    } else {
        const mqtt = config.mqttExternal;
        settings.MQTT = {
            "Server": mqtt.host,
            "Port": parseInt(mqtt.port),
            "Tls": mqtt.tls,
            "Username": mqtt.user,
            "Password": config.useVault ? "{{vault:mqtt_password}}" : mqtt.password,
            "ContainerName": mqtt.containerName || "mosquitto",
            "ClientId": "electrostore-api"
        };
    }

    if (config.enableS3) {
        if (config.useS3) {
            settings.S3 = {
                "Enable": true,
                "Endpoint": "garage:3900",
                "AccessKey": config.useVault ? "{{vault:s3_access_key}}" : config.s3.accessKey,
                "SecretKey": config.useVault ? "{{vault:s3_secret_key}}" : config.s3.secretKey,
                "BucketName": config.s3.bucket,
                "Region": config.s3.region,
                "Secure": false
            };
        } else if (config.s3External) {
            settings.S3 = {
                "Enable": true,
                "Endpoint": config.s3External.endpoint,
                "AccessKey": config.useVault ? "{{vault:s3_access_key}}" : config.s3External.accessKey,
                "SecretKey": config.useVault ? "{{vault:s3_secret_key}}" : config.s3External.secretKey,
                "BucketName": config.s3External.bucket,
                "Region": config.s3External.region,
                "Secure": config.s3External.secure
            };
        }
    } else {
        settings.S3 = {
            "Enable": false
        };
    }

    if (!isLegacy) {
        settings.Kafka = {
            "BootstrapServers": "kafka:9092"
        };
        settings.Mtls = generateMtlsSettings(config, true);

        if (!config.enableLlm) {
            settings.Llm = {
                "Enable": false,
                "BaseUrl": "http://ollama:11434",
                "Model": "llama3.1:8b",
                "Endpoint": "api/chat",
                "ApiKey": "",
                "Temperature": 0.2,
                "Think": false,
                "TimeoutSeconds": 300,
                "SystemPrompt": DEFAULT_SYSTEM_PROMPT
            };
        } else {
            settings.Llm = {
                "Enable": true,
                "BaseUrl": config.llm.baseUrl,
                "Model": config.llm.model,
                "Endpoint": config.llm.endpoint,
                "ApiKey": config.useVault ? "{{vault:llm_api_key}}" : (config.llm.apiKey || ""),
                "Temperature": config.llm.temperature,
                "Think": config.llm.think,
                "TimeoutSeconds": config.llm.timeoutSeconds,
                "SystemPrompt": config.llm.systemPrompt || DEFAULT_SYSTEM_PROMPT
            };
        }

        if (config.enableStt) {
            settings.Stt = {
                "Enable": true,
                "BaseUrl": config.stt.baseUrl,
                "Endpoint": config.stt.endpoint || "audio/transcriptions",
                "Model": config.stt.model,
                "ApiKey": config.useVault ? "{{vault:stt_api_key}}" : (config.stt.apiKey || "")
            };
        } else {
            settings.Stt = {
                "Enable": false,
                "BaseUrl": "http://whisper:9000",
                "Endpoint": "audio/transcriptions",
                "Model": "whisper-1",
                "ApiKey": ""
            };
        }
    }

    settings.Jwt = {
        "Key": config.useVault ? "{{vault:jwt_key}}" : config.jwt.key,
        "Issuer": config.jwt.issuer,
        "Audience": config.jwt.audience,
        "ExpireDays": parseInt(config.jwt.expireDays)
    };

    settings.Encryption = {
        "HexKey": config.useVault ? "{{vault:aes_key}}" : config.aes.key
    };

    settings.Auth = {
        // the password login can't be disabled without an SSO provider (the API ignores it too)
        "EnablePasswordLogin": config.enablePasswordLogin || config.oauthProviders.length === 0,
        "EnableSignUp": config.enableSignUp
    };

    if (config.oauthProviders.length > 0) {
        settings.OAuth = {};
        config.oauthProviders.forEach(provider => {
            const name = toSnakeCase(provider.displayName);
            settings.OAuth[toCamelCase(provider.displayName)] = {
                "ClientId": config.useVault ? `{{vault:oauth_${name}_client_id}}` : provider.clientId,
                "ClientSecret": config.useVault ? `{{vault:oauth_${name}_client_secret}}` : provider.clientSecret,
                "Authority": provider.authority,
                "RedirectUri": provider.redirectUri,
                "Scope": provider.scope,
                "GroupMapping": {
                    "User": provider.groupMapping.user,
                    "Moderator": provider.groupMapping.moderator,
                    "Admin": provider.groupMapping.admin
                },
                "DisplayName": provider.displayName,
                "IconUrl": provider.iconUrl
            };
        });
    }

    if (config.useVault) {
        settings.Vault = {
            "Enable": true,
            "Addr": config.vault.addr,
            "Token": config.vault.token,
            "Path": config.vault.path,
            "MountPoint": config.vault.mountPoint
        };
    } else {
        settings.Vault = {
            "Enable": false
        };
    }

    // SMTP configuration for legacy versions (integrated in API)
    if (isLegacy && config.enableSMTP && config.smtp) {
        settings.SMTP = {
            "Host": config.smtp.host,
            "Port": Number.parseInt(config.smtp.port),
            "Username": config.useVault ? "{{vault:smtp_user}}" : config.smtp.user,
            "Password": config.useVault ? "{{vault:smtp_password}}" : config.smtp.password,
            "From": config.smtp.from
        };
    }

    settings.NotifServiceHealthUrl = "http://electrostoreNOTIF:5000/health";
    settings.CRONServiceHealthUrl = "http://electrostoreCRON:5000/health";
    settings.WORKERServiceHealthUrl = "http://electrostoreWORKER:5000/health";
    
    settings.DemoMode = false;
    settings.FrontendUrl = config.frontUrl;
    settings.AllowedOrigins = config.allowedOrigins;
    settings.AppLanguage = config.appLanguage;
    settings.FileValidation = {
        "MaxDocumentSizeMB": config.fileValidation.maxDocumentSizeMB,
        "MaxImageSizeMB": config.fileValidation.maxImageSizeMB,
        "AllowedImageMimeTypes": config.fileValidation.allowedImageMimeTypes,
        "AllowedDocumentMimeTypes": config.fileValidation.allowedDocumentMimeTypes
    };
    settings.FileValidation.MaxFirmwareSizeMB = 4;
    // Remote ledstore firmware update: the ledstore downloads the binary from this URL (the public URL of the API)
    // within OtaWindowSeconds of the update command.
    settings.Ledstore = {
        "OtaWindowSeconds": 600,
        "PublicApiUrl": config.apiUrlObj.toString().replace(/\/+$/, '')
    };
    settings.FileValidation.MaxAudioSizeMB = config.fileValidation.maxAudioSizeMB;
    settings.FileValidation.AllowedAudioMimeTypes = config.fileValidation.allowedAudioMimeTypes;

    return JSON.stringify(settings, null, 2);
}

// Generate appsettings.json for NOTIF service
function generateNotifAppsettings(config) {
    const settings = {
        "Logging": {
            "LogLevel": {
                "Default": "Information",
                "Microsoft": "Warning"
            }
        },
        "Kestrel": {
            "Endpoints": {
                "Http": {
                    "Url": "http://0.0.0.0:5000",
                    "Protocols": "Http1"
                }
            }
        },
        "Startup": {
            "MaxRetryAttempts": 10,
            "RetryDelaySeconds": 5
        }
    };

    settings.Kafka = {
        "BootstrapServers": "kafka:9092",
        "ConsumerGroupId": "notif-service"
    };

    settings.ApiServiceGrpcUrl = getApiServiceGrpcUrl(config);
    settings.Mtls = generateMtlsSettings(config, false);

    if (config.useVault) {
        settings.Vault = {
            "Enable": true,
            "Addr": config.vault.addr,
            "Token": config.vault.token,
            "Path": config.vault.path,
            "MountPoint": config.vault.mountPoint
        };
    } else {
        settings.Vault = {
            "Enable": false
        };
    }

    if (config.enableSMTP && config.smtp) {
        settings.SMTP = {
            "Enable": true,
            "Host": config.smtp.host,
            "Port": parseInt(config.smtp.port),
            "Username": config.smtp.user,
            "Password": config.useVault ? "{{vault:smtp_password}}" : config.smtp.password,
            "From": config.smtp.from,
            "EnableSsl": config.smtp.enableSsl
        };
    } else {
        settings.SMTP = {
            "Enable": false
        };
    }

    if (config.enableVapid && config.vapid) {
        settings.VAPID = {
            "Enable": true,
            "Subject": config.vapid.subject,
            "PublicKey": config.vapid.publicKey,
            "PrivateKey": config.useVault ? "{{vault:vapid_private_key}}" : config.vapid.privateKey
        };
    } else {
        settings.VAPID = {
            "Enable": false,
            "Subject": "mailto:admin@electrostore.local",
            "PublicKey": "",
            "PrivateKey": ""
        };
    }

    return JSON.stringify(settings, null, 2);
}

// Generate appsettings.json for CRON service
function generateCronAppsettings(config) {
    const settings = {
        "Logging": {
            "LogLevel": {
                "Default": "Information",
                "Microsoft.AspNetCore": "Warning",
                "Quartz": "Warning"
            }
        },
        "Kestrel": {
            "Endpoints": {
                "Http": {
                    "Url": "http://0.0.0.0:5000",
                    "Protocols": "Http1"
                }
            }
        },
        "Startup": {
            "MaxRetryAttempts": 10,
            "RetryDelaySeconds": 5
        }
    };

    settings.Kafka = {
        "BootstrapServers": "kafka:9092",
        "CronConsumerGroupId": "cron-service-events"
    };

    settings.ApiServiceGrpcUrl = getApiServiceGrpcUrl(config);
    settings.Mtls = generateMtlsSettings(config, false);
    settings.CronRefreshIntervalMinutes = 60;
    settings.AppLanguage = config.appLanguage;

    if (config.useVault) {
        settings.Vault = {
            "Enable": true,
            "Addr": config.vault.addr,
            "Token": config.vault.token,
            "Path": config.vault.path,
            "MountPoint": config.vault.mountPoint
        };
    } else {
        settings.Vault = {
            "Enable": false
        };
    }

    return JSON.stringify(settings, null, 2);
}

// Generate appsettings.json for WORKER service
function generateWorkerAppsettings(config) {
    const settings = {
        "Logging": {
            "LogLevel": {
                "Default": "Information",
                "Microsoft.AspNetCore": "Warning"
            }
        },
        "Kestrel": {
            "Endpoints": {
                "Http": {
                    "Url": "http://0.0.0.0:5000",
                    "Protocols": "Http1"
                }
            }
        },
        "Startup": {
            "MaxRetryAttempts": 10,
            "RetryDelaySeconds": 5
        }
    };

    settings.Kafka = {
        "BootstrapServers": "kafka:9092",
        "ConsumerGroupId": "worker-service"
    };

    if (config.useMQTT) {
        settings.MQTT = {
            "Host": "electrostore-mqtt",
            "Port": "1883",
            "Tls": false,
            "Username": config.mqtt.user,
            "Password": config.useVault ? "{{vault:mqtt_password}}" : config.mqtt.password,
            "ContainerName": "electrostore-mqtt",
            "ClientId": "electrostore-worker"
        };
    } else {
        const mqtt = config.mqttExternal;
        settings.MQTT = {
            "Host": mqtt.host,
            "Port": mqtt.port,
            "Tls": mqtt.tls,
            "Username": mqtt.user,
            "Password": config.useVault ? "{{vault:mqtt_password}}" : mqtt.password,
            "ContainerName": mqtt.containerName || "mosquitto",
            "ClientId": "electrostore-worker"
        };
    }

    settings.ApiServiceGrpcUrl = getApiServiceGrpcUrl(config);
    settings.Mtls = generateMtlsSettings(config, false);

    if (config.useVault) {
        settings.Vault = {
            "Enable": true,
            "Addr": config.vault.addr,
            "Token": config.vault.token,
            "Path": config.vault.path,
            "MountPoint": config.vault.mountPoint
        };
    } else {
        settings.Vault = {
            "Enable": false
        };
    }

    return JSON.stringify(settings, null, 2);
}

// Generate .env file
function generateEnvFile(config) {
    const isLegacy = isLegacyVersion(config.appVersion);
    
    let env = `# .env file for ElectroStore\n`;

    env += `# Generated on ${new Date().toLocaleDateString()}\n`;
    env += `# This file contains environment variables used by docker-compose.yml\n\n`;
    
    env += `# General configuration\n`;
    env += `PROJECT_NAME=electrostore\n`;
    env += `ENVIRONMENT=${config.appVersion == 'latest' ? 'Development' : 'Production'}\n\n`;
    
    env += `# Docker image versions\n`;
    const imageTag = config.local ? config.local.imageTag : config.appVersion;
    Object.keys(LOCAL_SERVICES).forEach(service => {
        const prefix = LOCAL_SERVICES[service].env;
        if (config.local) {
            env += `${prefix}_IMAGE=${getLocalImageName(config, service)}\n`;
        }
        env += `${prefix}_VERSION=${imageTag}\n`;
    });
    env += `KAFKA_VERSION=4.2.1\n`;
    
    if (config.useMariaDB) {
        env += `MARIADB_VERSION=11.7.2\n`;
    }
    if (config.useMQTT) {
        env += `MQTT_VERSION=2.0.20\n`;
    }
    if (config.enableS3 && config.useS3) {
        env += `GARAGE_VERSION=v2.0.0\n`;
    }
    env += `\n`;

    if (config.enableVapid && config.vapid) {
        env += `# VAPID (Web Push Notifications)\n`;
        env += `VAPID_PUBLIC_KEY=${config.vapid.publicKey}\n`;
        env += `VAPID_PRIVATE_KEY=${config.vapid.privateKey}\n\n`;
    }
    
    if (!config.useTraefik) {
        env += `# Ports\n`;
        env += `API_PORT=${config.apiPort}\n`;
        env += `FRONTEND_PORT=${config.frontendPort}\n\n`;
    }
    
    if (config.useMariaDB) {
        env += `# MariaDB (integrated service)\n`;
        env += `MARIADB_DATABASE=${config.mariadb.database}\n`;
        env += `MARIADB_USER=${config.mariadb.user}\n`;
        env += `MARIADB_PASSWORD=${config.mariadb.password}\n`;
        env += `MARIADB_ROOT_PASSWORD=${config.mariadb.rootPassword}\n\n`;
    }
    
    if (config.useMQTT) {
        env += `# MQTT (integrated service)\n`;
        env += `MQTT_USER=${config.mqtt.user}\n`;
        env += `MQTT_PASSWORD=${config.mqtt.password}\n\n`;
    }
    
    if (config.enableS3 && config.useS3) {
        env += `# S3 Garage - API service (integrated service)\n`;
        env += `S3_ACCESS_KEY=${config.s3.accessKey}\n`;
        env += `S3_SECRET_KEY=${config.s3.secretKey}\n`;
        env += `S3_BUCKET=${config.s3.bucket}\n`;
        env += `S3_REGION=${config.s3.region}\n\n`;
    }
    
    return env;
}

// Generate setup.sh script
function generateSetupScript(config) {
    const isLegacy = isLegacyVersion(config.appVersion);
    let script = `#!/bin/bash
# ElectroStore Configuration Script
# Generated on ${new Date().toLocaleDateString()}

set -e

echo "====================================="
echo "ElectroStore Configuration"
echo "====================================="
echo ""

`;
    if (config.local && config.local.build) {
        const quote = value => `'${value.replace(/'/g, `'\\''`)}'`;
        script += `# Clone repository
echo "Cloning ElectroStore repository..."
if [ -d "electrostore" ]; then
    echo "Folder 'electrostore' already exists, skipping clone: the images are built from its current content."
    echo "Delete it to clone the repository and branch selected in the generator."
else
    git clone --branch ${quote(config.local.branch)} ${quote(config.local.repository)} electrostore
fi
echo ""

echo "Building the images..."
docker compose build
echo ""

`;
    } else if (config.local) {
        const images = getLocalImageReferences(config).join(' ');
        script += `# Check the locally built images
echo "Checking the local images..."
for image in ${images}; do
    if ! docker image inspect "$image" >/dev/null 2>&1; then
        echo "Image $image not found: build or tag it first."
        exit 1
    fi
done
echo ""

`;
    }

    if (isMtlsEnabled(config)) {
        // Before any "docker compose up": Kafka and the services mount their certificate folder at startup.
        // The script runs as root in a temporary container (the Kafka image already ships OpenSSL) so that it can give
        // each folder to the user of its container: 3216 for the ElectroStore images, 1000 for apache/kafka.
        script += `# mTLS certificates of the internal services
echo "Generating the mTLS certificates (private CA + one certificate per service)..."
mkdir -p ./config/certs
docker run --rm --user 0:0 --entrypoint sh \\
    -e SERVICE_UID=3216 -e KAFKA_UID=1000 \\
    -v "$PWD/config/certs:/certs" \\
    -v "$PWD/generate-mtls-certs.sh:/generate-mtls-certs.sh:ro" \\
    apache/kafka:\${KAFKA_VERSION:-4.2.1} /generate-mtls-certs.sh /certs
echo "mTLS certificates ready in config/certs (keep config/certs/ca/ca.key safe: it is never mounted in a container)"
echo ""

`;
    }

    if (config.useVault) {
        script += `# Vault Configuration
echo "Configuring HashiCorp Vault..."

export VAULT_TOKEN='${config.vault.token}'

echo "Enabling KV v2 engine..."
docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault secrets enable -version=2 -path=${config.vault.mountPoint} kv || echo "KV engine already enabled"

echo "Storing secrets in Vault..."
`;

        script += `docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault kv put ${config.vault.mountPoint}/${config.vault.path} mariadb_password='${config.useMariaDB ? config.mariadb.password : config.mariadbExternal.password}'
`;

        script += `docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} mqtt_password='${config.useMQTT ? config.mqtt.password : config.mqttExternal.password}'
`;

        script += `docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} aes_key='${config.aes.key}'
`;

        if (config.enableSMTP && config.smtp) {
            script += `docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} smtp_password='${config.smtp.password}'
`;
        }

        if (config.enableVapid && config.vapid) {
            script += `docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} vapid_private_key='${config.vapid.privateKey}'
`;
        }

        script += `docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} jwt_key='${config.jwt.key}'
`;

        if (config.oauthProviders.length > 0) {
            config.oauthProviders.forEach(provider => {
                const name = toSnakeCase(provider.displayName);
                script += `docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} oauth_${name}_client_id='${provider.clientId}'
`;
                script += `docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} oauth_${name}_client_secret='${provider.clientSecret}'
`;
            });
        }

        script += `
echo "Vault configuration completed"
echo ""

`;
    }

    if (config.enableS3 && config.useS3) {
        script += `# S3 Garage Configuration
echo "Configuring Garage S3..."

echo "Starting Garage..."
docker compose up -d garage`;

        if (!isLegacy) {
            script += `

echo "Initializing Kafka..."
docker compose up -d kafka`;
        }

script += `

echo "Waiting for Garage to start (10 seconds)..."
sleep 10

echo "Configuring Garage cluster..."
GARAGE_NODE_ID=$(docker exec electrostore-garage /garage status | grep -oP '[0-9a-f]{16}' | head -n 1)
GARAGE_CAPACITY=10000000000 # 10GB, adjust as needed
docker exec electrostore-garage /garage layout assign $GARAGE_NODE_ID -z dc1 --capacity $GARAGE_CAPACITY || true
docker exec electrostore-garage /garage layout apply --version 1

echo "Creating S3 access keys..."
GARAGE_API_ACCESS_KEY="${config.s3.accessKey}"
GARAGE_API_SECRET_KEY="${config.s3.secretKey}"
echo "API Access Key: \$GARAGE_API_ACCESS_KEY"
echo "API Secret Key: \$GARAGE_API_SECRET_KEY"
echo "Creating bucket ${config.s3.bucket} for API service..."
docker exec electrostore-garage /garage key import -n electrostore-key --yes $GARAGE_API_ACCESS_KEY $GARAGE_API_SECRET_KEY
docker exec electrostore-garage /garage bucket create ${config.s3.bucket}
docker exec electrostore-garage /garage bucket allow --read --write ${config.s3.bucket} --key electrostore-key
`;

        if (config.useVault) {
            script += `
echo "Storing S3 keys in Vault..."
docker exec -e VAULT_TOKEN="$VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} s3_access_key="$GARAGE_API_ACCESS_KEY" s3_secret_key="$GARAGE_API_SECRET_KEY"
`;
        }

        script += `
#rm /tmp/garage_keys.txt

echo "Garage configuration completed"
echo ""

`;
    }

    if (config.useMQTT) {
        script += `# MQTT Configuration
echo "Configuring Mosquitto MQTT..."

echo "Hashing MQTT password with temporary container..."
docker run --rm -v "./config/mosquitto:/temp" eclipse-mosquitto:\${MQTT_VERSION:-2.0.20} sh -c "cp /temp/mosquitto.passwd /tmp/mosquitto.passwd && mosquitto_passwd -U /tmp/mosquitto.passwd && cat /tmp/mosquitto.passwd > /temp/mosquitto.passwd"

echo "Starting Mosquitto..."
docker compose up -d mqtt

echo "MQTT configuration completed"
echo ""

`;
    }

    if (!isLegacy) {
        const kafkaBootstrap = getKafkaAdminBootstrap(config);
        // Kafka is otherwise only started by the Garage step: without S3 the loop below would wait forever
        script += `# await Kafka readiness
echo "Starting Kafka..."
docker compose up -d kafka
echo "Waiting for Kafka to be ready..."
while ! docker exec electrostore-kafka /opt/kafka/bin/kafka-broker-api-versions.sh --bootstrap-server ${kafkaBootstrap} >/dev/null 2>&1; do
    echo "Kafka is not ready yet. Waiting..."
    sleep 5
done
echo "Kafka is ready."

# Configure Kafka topics
echo "Configuring Kafka topics..."
docker exec electrostore-kafka /opt/kafka/bin/kafka-topics.sh --create --topic notification-requests --bootstrap-server ${kafkaBootstrap} --replication-factor 1 --partitions 3 || echo "Topic 'notification-requests' already exists"
docker exec electrostore-kafka /opt/kafka/bin/kafka-topics.sh --create --topic cronjob-events --bootstrap-server ${kafkaBootstrap} --replication-factor 1 --partitions 3 || echo "Topic 'cronjob-events' already exists"
docker exec electrostore-kafka /opt/kafka/bin/kafka-topics.sh --create --topic mqtt-user-events --bootstrap-server ${kafkaBootstrap} --replication-factor 1 --partitions 3 || echo "Topic 'mqtt-user-events' already exists"
`;
    }



    script += `# Start all services
echo "Starting all services..."
docker compose up -d
`;

/*     if (config.useTraefik) {
        script += `
echo "Checking and creating Traefik network if needed..."
docker network inspect ${config.traefik.network} >/dev/null 2>&1 || docker network create ${config.traefik.network}

echo "Connecting containers to Traefik network..."
docker network connect ${config.traefik.network} electrostore-api 2>/dev/null || echo "API déjà connecté au réseau Traefik"
docker network connect ${config.traefik.network} electrostore-frontend 2>/dev/null || echo "Frontend déjà connecté au réseau Traefik"
`;
    } */

    script += `
echo ""
echo "====================================="
echo "Configuration completed!"
echo "====================================="
echo ""
echo "Application access:"
echo "${'Frontend: ' + config.frontUrlObj.toString()}"
echo "${'API: ' + config.apiUrlObj.toString()}"
echo ""
`;

    if (config.enableS3 && config.useS3) {
        script += `echo "S3 Garage:"
echo "  Endpoint: http://localhost:3900"
echo "  Bucket: ${config.s3.bucket}"
echo "  Access Key: (see .env)"
echo "  Secret Key: (see .env)"
echo ""
`;
    }

    if (config.useMQTT) {
        script += `echo "MQTT:"
echo "  Host: localhost:1883"
echo "  User: ${config.mqtt.user}"
echo "  Password: (see .env)"
echo ""
`;
    }

    return script;
}

// Generate Garage configuration file
function generateGarageConfig(config) {
    const rpcSecret = generateRandomHexaKey(64);
    return `metadata_dir = "/meta"
data_dir = "/data"
db_engine = "sqlite"
replication_factor = 1

rpc_bind_addr = "[::]:3901"
rpc_public_addr = "127.0.0.1:3901"
rpc_secret = "${rpcSecret}"

[s3_api]
s3_region = "${config.s3.region}"
api_bind_addr = "[::]:3900"
root_domain = ".s3.garage.localhost"

[s3_web]
bind_addr = "[::]:3902"
root_domain = ".web.garage.localhost"
index = "index.html"
`;
}

// Generate Mosquitto configuration file
function generateMosquittoConfig(config) {
    return `listener 1883
persistence true
persistence_location /mosquitto/data/
password_file /mosquitto/config/mosquitto.passwd
acl_file /mosquitto/config/mosquitto.acl
allow_anonymous false
`;
}

// Generate Mosquitto ACL file.
// Each store (ESP) authenticates with its mqtt_name_store as username (the API only accepts [A-Za-z0-9._-] there,
// so "%u" can never contain a wildcard or a topic separator). A store can therefore only:
//   - subscribe to its own electrostore/<name>/leds and electrostore/<name>/update (firmware update commands)
//   - publish to its own electrostore/<name>/status (including its Last Will)
// It cannot read other stores' topics, subscribe to "#" / "$SYS/#" or publish anywhere else.
// The service account (API + Worker) is limited to what the services actually do.
function generateMosquittoAcl(config) {
    return `# Service account used by electrostoreAPI (publishes LED commands) and electrostoreWORKER (reads store status)
user ${config.mqtt.user}
topic write electrostore/+/leds
topic write electrostore/+/update
topic read electrostore/+/status

# Store accounts (ESP): username == mqtt_name_store
pattern read electrostore/%u/leds
pattern read electrostore/%u/update
pattern write electrostore/%u/status
`;
}

// Traefik terminates TLS for MQTT only when Traefik + TLS are enabled (automatic certificate, nothing to upload on the ESP)
function isMqttBehindTraefikTls(config) {
    return !!(config.useMQTT && config.useTraefik && config.traefik && config.traefik.tlsEnable);
}

function getMqttPublicHost(config) {
    return config.mqtt.publicHost || ('mqtt.' + config.frontUrlObj.hostname);
}

// Mutual TLS between API / CRON / NOTIF / WORKER / Kafka (not available for the legacy all-in-one API)
function isMtlsEnabled(config) {
    return !!config.enableMtls && !isLegacyVersion(config.appVersion);
}

// gRPC URL of the API used by CRON / NOTIF / WORKER (https once mTLS is enabled: the API certificate is issued for "electrostoreAPI")
function getApiServiceGrpcUrl(config) {
    return isMtlsEnabled(config) ? "https://electrostoreAPI:5001" : "http://electrostoreAPI:5001";
}

// Bootstrap server used from inside the Kafka container (healthcheck, topic creation): with mTLS, the loopback-only LOCAL listener
function getKafkaAdminBootstrap(config) {
    return isMtlsEnabled(config) ? "127.0.0.1:9094" : "localhost:9092";
}

// "Mtls" section of a service's appsettings.json: the certificate folder is mounted on /app/certs
function generateMtlsSettings(config, isApi) {
    const settings = {
        "Enable": isMtlsEnabled(config),
        "CaCertPath": "/app/certs/ca.crt",
        "CertPath": "/app/certs/tls.crt",
        "KeyPath": "/app/certs/tls.key"
    };
    if (isApi) {
        // Only these services may call the gRPC endpoint (common names given by generate-mtls-certs.sh)
        settings.AllowedClientNames = ["electrostore-cron", "electrostore-notif", "electrostore-worker"];
    }
    return settings;
}

// Generate generate-mtls-certs.sh: private CA + one certificate per internal service (POSIX sh + OpenSSL).
// setup.sh / setup.ps1 run it in a temporary container; it also works with a local OpenSSL (Kubernetes, Swarm...).
function generateMtlsCertsScript(config) {
    return `#!/bin/sh
# Generates the private CA and the mutual TLS certificates of the ElectroStore internal services
# (gRPC calls to electrostoreAPI and the Kafka broker). Needs OpenSSL 1.1.1 or later.
#
# Usage: ./generate-mtls-certs.sh [output_dir]        (default: ./config/certs)
#
# Output, one folder per service, each holding ca.crt + tls.crt + tls.key
# (the same names as a Kubernetes TLS secret or a cert-manager Certificate):
#   <output_dir>/ca/            ca.crt + ca.key: the private CA. Never mount ca.key in a container.
#   <output_dir>/api/           electrostoreAPI (gRPC server, Kafka client)
#   <output_dir>/cron/          electrostoreCRON (gRPC + Kafka client)
#   <output_dir>/notif/         electrostoreNOTIF (gRPC + Kafka client)
#   <output_dir>/worker/        electrostoreWORKER (gRPC + Kafka client)
#   <output_dir>/kafka/         Kafka broker, plus keystore.pem (tls.key + tls.crt, the format Kafka reads)
#
# Running it again keeps the existing CA and certificates. Environment variables:
#   RENEW=1            issue new service certificates with the existing CA (then restart the services)
#   CA_DAYS            CA validity in days (default 3650)
#   CERT_DAYS          service certificate validity in days (default 825)
#   API_EXTRA_SANS     extra subjectAltName entries for the API certificate,
#                      e.g. "DNS:electrostore-api.electrostore.svc.cluster.local"
#   KAFKA_EXTRA_SANS   the same for the Kafka broker certificate
#   SERVICE_UID        if set, owner given to the api/cron/notif/worker folders (3216 in the ElectroStore images)
#   KAFKA_UID          if set, owner given to the kafka folder (1000 in the apache/kafka image)
set -eu

OUT="\${1:-./config/certs}"
CA_DAYS="\${CA_DAYS:-3650}"
CERT_DAYS="\${CERT_DAYS:-825}"
RENEW="\${RENEW:-0}"

umask 077
mkdir -p "$OUT/ca"

if [ -f "$OUT/ca/ca.key" ] && [ -f "$OUT/ca/ca.crt" ]; then
    echo "Using the existing CA ($OUT/ca/ca.crt)"
else
    echo "Creating the ElectroStore internal CA..."
    openssl req -x509 -new -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -sha256 \\
        -keyout "$OUT/ca/ca.key" -out "$OUT/ca/ca.crt" -days "$CA_DAYS" \\
        -subj "/O=ElectroStore/CN=ElectroStore internal CA" \\
        -addext "basicConstraints=critical,CA:TRUE,pathlen:0" \\
        -addext "keyUsage=critical,keyCertSign,cRLSign" \\
        -addext "subjectKeyIdentifier=hash"
fi

# issue <folder> <common name> <subjectAltName>
issue() {
    dir="$OUT/$1"
    # A certificate is kept only if it was issued by the current CA (a new CA re-issues everything).
    if [ "$RENEW" != "1" ] && [ -f "$dir/tls.key" ] && [ -f "$dir/tls.crt" ] \\
        && openssl verify -CAfile "$OUT/ca/ca.crt" "$dir/tls.crt" >/dev/null 2>&1; then
        echo "Keeping the existing certificate of $2 ($dir/tls.crt)"
        cp "$OUT/ca/ca.crt" "$dir/ca.crt"
        return 0
    fi
    echo "Issuing the certificate of $2..."
    mkdir -p "$dir"
    openssl req -new -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -sha256 \\
        -keyout "$dir/tls.key" -out "$dir/tls.csr" -subj "/O=ElectroStore/CN=$2"
    # Every certificate is used both as a server (gRPC endpoint, Kafka listener) and as a client.
    cat > "$dir/tls.ext" <<EOF
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature
extendedKeyUsage=serverAuth,clientAuth
subjectAltName=$3
authorityKeyIdentifier=keyid
subjectKeyIdentifier=hash
EOF
    openssl x509 -req -sha256 -in "$dir/tls.csr" -CA "$OUT/ca/ca.crt" -CAkey "$OUT/ca/ca.key" \\
        -set_serial "0x$(openssl rand -hex 16)" -days "$CERT_DAYS" -extfile "$dir/tls.ext" -out "$dir/tls.crt"
    rm -f "$dir/tls.csr" "$dir/tls.ext"
    cp "$OUT/ca/ca.crt" "$dir/ca.crt"
}

# with_extra <subjectAltName> <extra entries>
with_extra() {
    if [ -n "$2" ]; then echo "$1,$2"; else echo "$1"; fi
}

issue api    electrostore-api    "$(with_extra "DNS:electrostoreAPI,DNS:api,DNS:electrostore-api,DNS:localhost" "\${API_EXTRA_SANS:-}")"
issue cron   electrostore-cron   "DNS:electrostoreCRON,DNS:cron,DNS:electrostore-cron"
issue notif  electrostore-notif  "DNS:electrostoreNOTIF,DNS:notif,DNS:electrostore-notif"
issue worker electrostore-worker "DNS:electrostoreWORKER,DNS:worker,DNS:electrostore-worker"
issue kafka  electrostore-kafka  "$(with_extra "DNS:kafka,DNS:electrostore-kafka,DNS:localhost" "\${KAFKA_EXTRA_SANS:-}")"
cat "$OUT/kafka/tls.key" "$OUT/kafka/tls.crt" > "$OUT/kafka/keystore.pem"

# The services run as non-root users inside read-only containers: give each one its own folder.
if [ -n "\${SERVICE_UID:-}" ]; then
    for service in api cron notif worker; do
        chown -R "$SERVICE_UID:$SERVICE_UID" "$OUT/$service" 2>/dev/null || echo "Warning: could not change the owner of $OUT/$service"
    done
fi
if [ -n "\${KAFKA_UID:-}" ]; then
    chown -R "$KAFKA_UID:$KAFKA_UID" "$OUT/kafka" 2>/dev/null || echo "Warning: could not change the owner of $OUT/kafka"
fi

echo "mTLS certificates are ready in $OUT"
`;
}

// Generate Mosquitto password file
function generateMosquittoPasswd(config) {
    return `${config.mqtt.user}:${config.mqtt.password}
`;
}

// Generate setup.ps1 script for Windows
function generateSetupScriptWindows(config) {
    const isLegacy = isLegacyVersion(config.appVersion);
    let script = `# ElectroStore Configuration Script (Windows)
# Generated on ${new Date().toLocaleDateString()}

$ErrorActionPreference = "Stop"

Write-Host "=====================================" -ForegroundColor Cyan
Write-Host "ElectroStore Configuration" -ForegroundColor Cyan
Write-Host "=====================================" -ForegroundColor Cyan
Write-Host ""

`;
    if (config.local && config.local.build) {
        const quote = value => `'${value.replace(/'/g, "''")}'`;
        script += `# Clone repository
Write-Host "Cloning ElectroStore repository..." -ForegroundColor Yellow
if (Test-Path "electrostore") {
    Write-Host "Folder 'electrostore' already exists, skipping clone: the images are built from its current content." -ForegroundColor Yellow
    Write-Host "Delete it to clone the repository and branch selected in the generator." -ForegroundColor Yellow
} else {
    git clone --branch ${quote(config.local.branch)} ${quote(config.local.repository)} electrostore
    if ($LASTEXITCODE -ne 0) { throw "git clone failed" }
}
Write-Host ""

Write-Host "Building the images..." -ForegroundColor Yellow
docker compose build
if ($LASTEXITCODE -ne 0) { throw "Image build failed" }
Write-Host ""

`;
    } else if (config.local) {
        const images = getLocalImageReferences(config).map(image => `"${image}"`).join(', ');
        script += `# Check the locally built images
Write-Host "Checking the local images..." -ForegroundColor Yellow
foreach ($image in @(${images})) {
    if (-not (docker images -q $image)) { throw "Image $image not found: build or tag it first." }
}
Write-Host ""

`;
    }

    if (isMtlsEnabled(config)) {
        script += `# mTLS certificates of the internal services
Write-Host "Generating the mTLS certificates (private CA + one certificate per service)..." -ForegroundColor Yellow
$CertsPath = Join-Path $PWD "config/certs"
New-Item -ItemType Directory -Force -Path $CertsPath | Out-Null
$CertsScript = Join-Path $PWD "generate-mtls-certs.sh"
docker run --rm --user 0:0 --entrypoint sh -e SERVICE_UID=3216 -e KAFKA_UID=1000 -v "\${CertsPath}:/certs" -v "\${CertsScript}:/generate-mtls-certs.sh:ro" apache/kafka:4.2.1 /generate-mtls-certs.sh /certs
if ($LASTEXITCODE -ne 0) { throw "mTLS certificate generation failed" }
Write-Host "mTLS certificates ready in config/certs (keep config/certs/ca/ca.key safe: it is never mounted in a container)" -ForegroundColor Green
Write-Host ""

`;
    }

    if (config.useVault) {
        script += `# Vault Configuration
Write-Host "Configuring HashiCorp Vault..." -ForegroundColor Yellow

$env:VAULT_TOKEN = '${config.vault.token}'

Write-Host "Enabling KV v2 engine..."
docker exec -e VAULT_TOKEN="$env:VAULT_TOKEN" ${config.vault.containerName} vault secrets enable -version=2 -path=${config.vault.mountPoint} kv
if ($LASTEXITCODE -ne 0) { Write-Host "KV engine already enabled" }

Write-Host "Storing secrets in Vault..."
`;

        script += `docker exec -e VAULT_TOKEN="$env:VAULT_TOKEN" ${config.vault.containerName} vault kv put ${config.vault.mountPoint}/${config.vault.path} mariadb_password='${config.useMariaDB ? config.mariadb.password : config.mariadbExternal.password}'
`;

        script += `docker exec -e VAULT_TOKEN="$env:VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} mqtt_password='${config.useMQTT ? config.mqtt.password : config.mqttExternal.password}'
`;

        if (config.enableSMTP && config.smtp) {
            script += `docker exec -e VAULT_TOKEN="$env:VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} smtp_password='${config.smtp.password}'
`;
        }

        if (config.enableVapid && config.vapid) {
            script += `docker exec -e VAULT_TOKEN="$env:VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} vapid_private_key='${config.vapid.privateKey}'
`;
        }

        script += `docker exec -e VAULT_TOKEN="$env:VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} jwt_key='${config.jwt.key}'
`;

        if (config.oauthProviders.length > 0) {
            config.oauthProviders.forEach(provider => {
                const name = toSnakeCase(provider.displayName);
                script += `docker exec -e VAULT_TOKEN="$env:VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} oauth_${name}_client_id='${provider.clientId}'
`;
                script += `docker exec -e VAULT_TOKEN="$env:VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} oauth_${name}_client_secret='${provider.clientSecret}'
`;
            });
        }

        script += `
Write-Host "Vault configuration completed" -ForegroundColor Green
Write-Host ""

`;
    }

    if (config.enableS3 && config.useS3) {
        script += `# S3 Garage Configuration
Write-Host "Configuring Garage S3..." -ForegroundColor Yellow

Write-Host "Starting Garage..."
docker compose up -d garage`;

        if (!isLegacy) {
            script += `

Write-Host "Initializing Kafka..."
docker compose up -d kafka`;
        }

script += `

Write-Host "Waiting for Garage to start (10 seconds)..."
Start-Sleep -Seconds 10

Write-Host "Configuring Garage cluster..."
$GARAGE_NODE_ID = (docker exec electrostore-garage /garage status) | Select-String -Pattern '[0-9a-f]{16}' | ForEach-Object { $_.Matches[0].Value } | Select-Object -First 1
$GARAGE_CAPACITY = 10000000000 # 10GB, adjust as needed
docker exec electrostore-garage /garage layout assign $GARAGE_NODE_ID -z dc1 --capacity $GARAGE_CAPACITY
docker exec electrostore-garage /garage layout apply --version 1

Write-Host "Creating S3 access keys..."
$GARAGE_API_ACCESS_KEY = "${config.s3.accessKey}"
$GARAGE_API_SECRET_KEY = "${config.s3.secretKey}"
Write-Host "API Access Key: $GARAGE_API_ACCESS_KEY"
Write-Host "API Secret Key: $GARAGE_API_SECRET_KEY"
Write-Host "Creating bucket ${config.s3.bucket} for API service..."
docker exec electrostore-garage /garage key import -n electrostore-key --yes $GARAGE_API_ACCESS_KEY $GARAGE_API_SECRET_KEY
docker exec electrostore-garage /garage bucket create ${config.s3.bucket}
docker exec electrostore-garage /garage bucket allow --read --write ${config.s3.bucket} --key electrostore-key
`;

        if (config.useVault) {
            script += `
Write-Host "Storing S3 keys in Vault..."
docker exec -e VAULT_TOKEN="$env:VAULT_TOKEN" ${config.vault.containerName} vault kv patch ${config.vault.mountPoint}/${config.vault.path} s3_access_key="$GARAGE_API_ACCESS_KEY" s3_secret_key="$GARAGE_API_SECRET_KEY"
`;
        }

        script += `
Write-Host "Garage configuration completed" -ForegroundColor Green
Write-Host ""

`;
    }

    if (config.useMQTT) {
        script += `# MQTT Configuration
Write-Host "Configuring Mosquitto MQTT..." -ForegroundColor Yellow

Write-Host "Hashing MQTT password with temporary container..."
$MqttConfigPath = Join-Path $PWD "config/mosquitto"
docker run --rm -v "\${MqttConfigPath}:/temp" eclipse-mosquitto:2.0.20 sh -c "cp /temp/mosquitto.passwd /tmp/mosquitto.passwd && mosquitto_passwd -U /tmp/mosquitto.passwd && cat /tmp/mosquitto.passwd > /temp/mosquitto.passwd"

Write-Host "Starting Mosquitto..."
docker compose up -d mqtt

Write-Host "MQTT configuration completed" -ForegroundColor Green
Write-Host ""

`;
    }

    if (!isLegacy) {
        const kafkaBootstrap = getKafkaAdminBootstrap(config);
        script += `# await Kafka readiness
Write-Host "Starting Kafka..."
docker compose up -d kafka
Write-Host "Waiting for Kafka to be ready..."
do {
    Start-Sleep -Seconds 5
    $kafkaReady = docker exec electrostore-kafka /opt/kafka/bin/kafka-broker-api-versions.sh --bootstrap-server ${kafkaBootstrap} 2>$null
} while ($LASTEXITCODE -ne 0)
Write-Host "Kafka is ready."

# Configure Kafka topics
Write-Host "Configuring Kafka topics..."
docker exec electrostore-kafka /opt/kafka/bin/kafka-topics.sh --create --topic notification-requests --bootstrap-server ${kafkaBootstrap} --replication-factor 1 --partitions 3
if ($LASTEXITCODE -ne 0) { Write-Host "Topic 'notification-requests' already exists" }
docker exec electrostore-kafka /opt/kafka/bin/kafka-topics.sh --create --topic cronjob-events --bootstrap-server ${kafkaBootstrap} --replication-factor 1 --partitions 3
if ($LASTEXITCODE -ne 0) { Write-Host "Topic 'cronjob-events' already exists" }
docker exec electrostore-kafka /opt/kafka/bin/kafka-topics.sh --create --topic mqtt-user-events --bootstrap-server ${kafkaBootstrap} --replication-factor 1 --partitions 3
if ($LASTEXITCODE -ne 0) { Write-Host "Topic 'mqtt-user-events' already exists" }
`;
    }

    script += `# Start all services
Write-Host "Starting all services..."
docker compose up -d

Write-Host ""
Write-Host "=====================================" -ForegroundColor Cyan
Write-Host "Configuration completed!" -ForegroundColor Green
Write-Host "=====================================" -ForegroundColor Cyan
Write-Host ""
Write-Host "Application access:"
Write-Host "${'Frontend: ' + config.frontUrlObj.toString()}"
Write-Host "${'API: ' + config.apiUrlObj.toString()}"
Write-Host ""
`;

    if (config.enableS3 && config.useS3) {
        script += `Write-Host "S3 Garage:"
Write-Host "  Endpoint: http://localhost:3900"
Write-Host "  Bucket: ${config.s3.bucket}"
Write-Host "  Access Key: (see .env)"
Write-Host "  Secret Key: (see .env)"
Write-Host ""
`;
    }

    if (config.useMQTT) {
        script += `Write-Host "MQTT:"
Write-Host "  Host: localhost:1883"
Write-Host "  User: ${config.mqtt.user}"
Write-Host "  Password: (see .env)"
Write-Host ""
`;
    }

    return script;
}

// Generate README file
function generateReadme(isLegacy, withMtls = false) {

    let readmeFile = `# ElectroStore - Docker Configuration

This file contains all necessary files to deploy ElectroStore with Docker.

## File Structure

- \`docker-compose.yml\` : Docker Compose configuration
- \`.env\` : Environment variables
- \`setup.sh\` : Automatic configuration script`;

    if (!isLegacy) {
        readmeFile += `
- \`config/api/appsettings.json\` : API configuration
- \`config/notif/appsettings.json\` : Notification service configuration
- \`config/cron/appsettings.json\` : CRON service configuration
- \`config/worker/appsettings.json\` : WORKER service configuration`;
    } else {
        readmeFile += `
- \`config/api/appsettings.json\` : API configuration (includes NOTIF settings)`;
    }

    if (withMtls) {
        readmeFile += `
- \`generate-mtls-certs.sh\` : creates the private CA and the mTLS certificates of the internal services in \`config/certs/\` (run by setup.sh)`;
    }

readmeFile += `

## Installation

1. Make sure Docker and Docker Compose are installed
2. Make the script executable:
   \`\`\`bash
   chmod +x setup.sh
   \`\`\`
3. Run the configuration script:
   \`\`\`bash
   ./setup.sh
   \`\`\`

The script will automatically configure:
- Garage S3 (if enabled): bucket creation and access keys
- MQTT (if enabled): configuration and password hashing
- All services will be started automatically

## Application Access

After startup, the application will be accessible at the configured URLs.
Check the setup.sh script output for details.

## Support

For more information, visit: https://github.com/vampi62/electrostore
`;
    return readmeFile;
}
