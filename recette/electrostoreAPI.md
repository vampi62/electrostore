# Recette — electrostoreAPI

See [recette/README.md](README.md) for the format and when to run this.

| Scenario | Preconditions | Steps | Expected result |
|---|---|---|---|
| Create a store and a zone | Logged in as admin | 1. Create a Zone. 2. Create a Store attached to the Zone, with `position_mode_store`. | Store is created, linked to the Zone, visible via `GET /stores/{id}`. |
| Move item stock between boxes | An Item exists with stock in Box A | 1. Move a quantity of the Item from Box A to Box B via the API. | `ItemsBoxs` quantities update correctly for both boxes; an `ItemsHistory` row is created with the correct user, item, box, and quantity. |
| Item threshold triggers low-stock condition | Item has `threshold_min_item` set | 1. Reduce the Item's stock below `threshold_min_item`. | The Item is flagged/returned as below threshold (verify against whatever endpoint/flag the frontend uses to show the alert badge). |
| Create a Command and attach a Carrier | A Carrier exists | 1. Create a Command with `id_carrier` set. 2. Request tracking (`is_tracking_requested`). | Command is created. Package-tracking Kafka publishing (`tracking-request-*`) is currently disabled in code (commented out, planned to return in a future version) — do **not** expect a Kafka message here until that lands; re-enable this check when it does (see [architecture.md](../docs/reference/architecture.md)). |
| Auth: login, refresh, logout | A user account exists | 1. Login. 2. Use the access token. 3. Refresh via refresh token. 4. Logout. | Tokens issued/rotated/revoked correctly; API rejects requests after logout. |
| SSO login (if configured) | An SSO provider is configured | 1. Login via the SSO flow. | User is created/matched by prefix and logged in (see recent "Handle SSO auth methods by prefix" change). |
| Internal mTLS (if enabled) | Stack generated with "Enable mutual TLS between the backend services", `setup.sh` run | 1. Check the logs of api, cron, notif and worker. 2. Open the status page (or `GET /api/status`). 3. Trigger a cross-service flow: create a store with MQTT credentials, force-run a cron job. 4. From another container on the `electrostore` network, call `electrostoreAPI:5001` and `kafka:9092` without a client certificate (e.g. `openssl s_client`). | 1. Each service logs `mTLS enabled: certificate '...' valid until ...`, no TLS error. 2. All services `healthy`, Kafka connected. 3. The WORKER applies the MQTT user, the cron job runs and its notification is sent. 4. Both handshakes are refused (`certificate required`). |

Add scenarios here as new endpoints/business rules are added, especially anything with side effects on other services (Kafka events, MQTT publishes).
