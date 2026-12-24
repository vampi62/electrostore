// Default MIME type lists
const DEFAULT_IMAGE_MIME_TYPES = [
    { mime: 'image/png', ext: '.png' },
    { mime: 'image/webp', ext: '.webp' },
    { mime: 'image/jpg', ext: '.jpg' },
    { mime: 'image/jpeg', ext: '.jpeg' },
    { mime: 'image/gif', ext: '.gif' },
    { mime: 'image/bmp', ext: '.bmp' },
];

const DEFAULT_DOCUMENT_MIME_TYPES = [
    { mime: 'application/pdf', ext: '.pdf' },
    { mime: 'application/msword', ext: '.doc' },
    { mime: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', ext: '.docx' },
    { mime: 'application/vnd.ms-excel', ext: '.xls' },
    { mime: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', ext: '.xlsx' },
    { mime: 'application/vnd.ms-powerpoint', ext: '.ppt' },
    { mime: 'application/vnd.openxmlformats-officedocument.presentationml.presentation', ext: '.pptx' },
    { mime: 'text/plain', ext: '.txt' },
    { mime: 'application/zip', ext: '.zip' },
    { mime: 'application/x-rar-compressed', ext: '.rar' },
    { mime: 'image/png', ext: '.png' },
    { mime: 'image/webp', ext: '.webp' },
    { mime: 'image/jpg', ext: '.jpg' },
    { mime: 'image/jpeg', ext: '.jpeg' },
    { mime: 'image/gif', ext: '.gif' },
    { mime: 'image/bmp', ext: '.bmp' },
];

const DEFAULT_AUDIO_MIME_TYPES = [
    { mime: 'audio/mpeg', ext: '.mp3' },
    { mime: 'audio/mp3', ext: '.mp3' },
    { mime: 'audio/wav', ext: '.wav' },
    { mime: 'audio/x-wav', ext: '.wav' },
    { mime: 'audio/webm', ext: '.webm' },
    { mime: 'audio/ogg', ext: '.ogg' },
    { mime: 'audio/mp4', ext: '.m4a' },
    { mime: 'audio/m4a', ext: '.m4a' },
];

const DEFAULT_SYSTEM_PROMPT = 'You are the inventory management assistant for electrostore. You can look up items, boxes, stores and tags using the tools made available to you. Any action that modifies the inventory (creating an item, creating a tag, attaching a tag to an item, moving/adjusting stock in a box, attaching a datasheet to an item) MUST be proposed through the corresponding tool. Proposing an action does not apply it - never tell the user an action has been completed, only that it has been proposed for their review. When several records are needed, propose all of them at once by calling the tools in parallel in the same turn, with sensible values instead of asking the user for each detail. Never guess an id: use the search and list tools to find the existing items, boxes, stores and tags.';

// Add a MIME type row to the given list
function addMimeType(containerId, mime = '', ext = '') {
    const container = document.getElementById(containerId);
    const row = document.createElement('div');
    row.className = 'mime-type-row';
    row.innerHTML = `
        <input type="text" placeholder="MIME type (e.g. image/png)" value="${mime}" class="mime-type-input">
        <input type="text" placeholder="Extension (e.g. .png)" value="${ext}" class="mime-ext-input">
        <button type="button" class="btn-remove" onclick="this.closest('.mime-type-row').remove()">Remove</button>
    `;
    container.appendChild(row);
}

// Initialize MIME type lists with default values
function initMimeTypes() {
    const imageContainer = document.getElementById('allowedImageMimeTypes');
    const docContainer = document.getElementById('allowedDocumentMimeTypes');
    const audioContainer = document.getElementById('allowedAudioMimeTypes');
    if (imageContainer) {
        imageContainer.innerHTML = '';
        DEFAULT_IMAGE_MIME_TYPES.forEach(({ mime, ext }) => addMimeType('allowedImageMimeTypes', mime, ext));
    }
    if (docContainer) {
        docContainer.innerHTML = '';
        DEFAULT_DOCUMENT_MIME_TYPES.forEach(({ mime, ext }) => addMimeType('allowedDocumentMimeTypes', mime, ext));
    }
    if (audioContainer) {
        audioContainer.innerHTML = '';
        DEFAULT_AUDIO_MIME_TYPES.forEach(({ mime, ext }) => addMimeType('allowedAudioMimeTypes', mime, ext));
    }
}

// Toggle section display based on checkboxes
function toggleSection(section) {
    console.log(`Toggling section: ${section}`);
    console.log(`use${section.charAt(0).toUpperCase() + section.slice(1)}`);
    const checkbox = document.getElementById(`use${section.charAt(0).toUpperCase() + section.slice(1)}`);
    const isChecked = checkbox ? checkbox.checked : false;
    
    switch(section) {
        case 'traefik':
            document.getElementById('section-traefik').style.display = isChecked ? 'block' : 'none';
            document.getElementById('section-ports').style.display = isChecked ? 'none' : 'block';
            toggleMqttTraefik();
            break;
        case 'mariadb':
            document.getElementById('section-mariadb-integrated').style.display = isChecked ? 'block' : 'none';
            document.getElementById('section-mariadb-external').style.display = isChecked ? 'none' : 'block';
            break;
        case 'mqtt':
            document.getElementById('section-mqtt-integrated').style.display = isChecked ? 'block' : 'none';
            document.getElementById('section-mqtt-external').style.display = isChecked ? 'none' : 'block';
            break;
        case 's3':
            document.getElementById('section-s3-integrated').style.display = isChecked ? 'block' : 'none';
            document.getElementById('section-s3-external').style.display = isChecked ? 'none' : 'block';
            break;
        case 'vault':
            document.getElementById('section-vault').style.display = isChecked ? 'block' : 'none';
            break;
    }
}

// Toggle S3 activation
function toggleS3Enable() {
    const enabled = document.getElementById('enableS3').checked;
    document.getElementById('section-s3-choice').style.display = enabled ? 'block' : 'none';
    
    if (enabled) {
        // If S3 is enabled, show appropriate section based on useS3 toggle
        toggleSection('s3');
    } else {
        // If S3 is disabled, hide all S3 sections
        document.getElementById('section-s3-integrated').style.display = 'none';
        document.getElementById('section-s3-external').style.display = 'none';
    }
}

// Toggle SMTP
function toggleSMTP() {
    const enabled = document.getElementById('enableSMTP').checked;
    document.getElementById('section-smtp').style.display = enabled ? 'block' : 'none';
}

// Toggle VAPID
function toggleVapid() {
    const enabled = document.getElementById('enableVapid').checked;
    document.getElementById('section-vapid').style.display = enabled ? 'block' : 'none';
}

// Toggle LLM chat assistant
function toggleLlm() {
    const enabled = document.getElementById('enableLlm').checked;
    document.getElementById('section-llm').style.display = enabled ? 'block' : 'none';
}

// Toggle the custom LLM system prompt editor
function toggleLlmSystemPrompt() {
    const enabled = document.getElementById('llmCustomSystemPromptEnable').checked;
    document.getElementById('llmSystemPrompt').value = enabled ? DEFAULT_SYSTEM_PROMPT : '';
    document.getElementById('section-llm-system-prompt').style.display = enabled ? 'block' : 'none';
}

// Toggle speech-to-text
function toggleStt() {
    const enabled = document.getElementById('enableStt').checked;
    document.getElementById('section-stt').style.display = enabled ? 'block' : 'none';
}

// Toggle LLM chat assistant
function toggleLlm() {
    const enabled = document.getElementById('enableLlm').checked;
    document.getElementById('section-llm').style.display = enabled ? 'block' : 'none';
}

// Toggle the custom LLM system prompt editor
function toggleLlmSystemPrompt() {
    const enabled = document.getElementById('llmCustomSystemPromptEnable').checked;
    document.getElementById('llmSystemPrompt').value = enabled ? DEFAULT_SYSTEM_PROMPT : '';
    document.getElementById('section-llm-system-prompt').style.display = enabled ? 'block' : 'none';
}

// Toggle speech-to-text
function toggleStt() {
    const enabled = document.getElementById('enableStt').checked;
    document.getElementById('section-stt').style.display = enabled ? 'block' : 'none';
}

// Toggle internal mutual TLS
function toggleMtls() {
    const enabled = document.getElementById('enableMtls').checked;
    document.getElementById('section-mtls').style.display = enabled ? 'block' : 'none';
}

// Toggle Traefik TLS
function toggleTraefikTLS() {
    const enabled = document.getElementById('traefikTlsEnable').checked;
    document.getElementById('section-traefik-tls').style.display = enabled ? 'block' : 'none';
    toggleMqttTraefik();
}

// MQTT domain / entrypoint are only used when Traefik terminates TLS
function toggleMqttTraefik() {
    const enabled = document.getElementById('useTraefik').checked && document.getElementById('traefikTlsEnable').checked;
    document.getElementById('section-mqtt-traefik').style.display = enabled ? 'block' : 'none';
    document.getElementById('mqtt-plain-hint').style.display = enabled ? 'none' : 'block';
}

// Git settings are only used when the images are built from source
function toggleLocalMode() {
    const build = document.getElementById('localMode').value === 'build';
    document.getElementById('section-local-git').style.display = build ? 'block' : 'none';
}

// Generate random password in field
function generatePassword(fieldId, length = 32) {
    const chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!@$%^&*()_+-=[]{}|;:,.<>?';
    let password = '';
    
    for (let i = 0; i < length; i++) {
        password += chars.charAt(Math.floor(Math.random() * chars.length));
    }
    
    document.getElementById(fieldId).value = password;
}

// Generate valid hexadecimal key
function generateHexaKey(fieldId, length) {
    const chars = '0123456789abcdef';
    let result = '';
    for (let i = 0; i < length; i++) {
        result += chars.charAt(Math.floor(Math.random() * chars.length));
    }
    document.getElementById(fieldId).value = result;
}

// Generate VAPID keys
async function generateVapidKeys() {
    const keyPair = await window.crypto.subtle.generateKey(
        {
            name: "ECDSA",
            namedCurve: "P-256",
        },
        true,
        ["sign", "verify"]
    );
    // Public key: export as raw uncompressed point (65 bytes) → base64url
    const publicKeyBuffer = await window.crypto.subtle.exportKey("raw", keyPair.publicKey);
    const publicKey = toURLSafeBase64(arrayBufferToBase64(publicKeyBuffer));
    // Private key: export as JWK and extract the 'd' field which is the raw 32-byte
    // EC scalar already encoded as base64url — required format for VAPID.
    // (pkcs8 wraps the key with ASN.1 metadata making it >32 bytes and invalid for VAPID)
    const privateKeyJwk = await window.crypto.subtle.exportKey("jwk", keyPair.privateKey);
    const privateKey = privateKeyJwk.d;
    document.getElementById('vapidPublicKey').value = publicKey;
    document.getElementById('vapidPrivateKey').value = privateKey;
    return { publicKey, privateKey };
}

function arrayBufferToBase64(buffer) {
  return btoa(String.fromCharCode(...new Uint8Array(buffer)));
}

function toURLSafeBase64(base64) {
  return base64
    .replace(/\+/g, "-")
    .replace(/\//g, "_")
    .replace(/=+$/, "");
}

// Add OAuth provider
function addOAuthProvider() {
    oauthProvidersCount++;
    const providerId = `oauth-${oauthProvidersCount}`;
    
    const providerHtml = `
        <div class="oauth-provider" id="${providerId}">
            <div class="oauth-provider-header">
                <h4>OAuth Provider #${oauthProvidersCount}</h4>
                <button type="button" class="btn-remove" onclick="removeOAuthProvider('${providerId}')">Remove</button>
            </div>
            
            <div class="form-group">
                <label>Display Name</label>
                <input type="text" name="${providerId}_displayName" placeholder="Google, GitHub, Azure AD...">
            </div>
            
            <div class="form-group">
                <label>Client ID</label>
                <input type="text" name="${providerId}_clientId">
            </div>
            
            <div class="form-group">
                <label>Client Secret</label>
                <input type="password" name="${providerId}_clientSecret">
            </div>
            
            <div class="form-group">
                <label>Authority</label>
                <input type="text" name="${providerId}_authority" placeholder="https://accounts.google.com">
            </div>
            
            <div class="form-group">
                <label>Redirect URI</label>
                <input type="text" name="${providerId}_redirectUri" placeholder="/signin-oauth">
            </div>
            
            <div class="form-group">
                <label>Scope</label>
                <input type="text" name="${providerId}_scope" placeholder="openid profile email">
            </div>
            
            <div class="form-group">
                <label>Icon URL</label>
                <input type="text" name="${providerId}_iconUrl" placeholder="https://example.com/icon.png">
            </div>
            
            <div class="form-group">
                <label>Group Mapping</label>
                <div class="oauth-group-mapping">
                    <div class="form-group">
                        <label>User</label>
                        <input type="text" name="${providerId}_groupUser" placeholder="users">
                    </div>
                    <div class="form-group">
                        <label>Moderator</label>
                        <input type="text" name="${providerId}_groupModerator" placeholder="moderators">
                    </div>
                    <div class="form-group">
                        <label>Admin</label>
                        <input type="text" name="${providerId}_groupAdmin" placeholder="admins">
                    </div>
                </div>
            </div>
        </div>
    `;
    
    document.getElementById('oauthProviders').insertAdjacentHTML('beforeend', providerHtml);
}

// Remove OAuth provider
function removeOAuthProvider(providerId) {
    document.getElementById(providerId).remove();
}

// Reset form
function resetForm() {
    document.getElementById('configForm').reset();
    document.getElementById('oauthProviders').innerHTML = '';
    oauthProvidersCount = 0;
    document.getElementById('result').classList.add('hidden');
    initializeForm();
}

// Handle version change
function handleVersionChange() {
    const version = document.getElementById('appVersion').value;
    const isLegacy = isLegacyVersion(version);

    document.getElementById('section-local').style.display = version === 'local' ? 'block' : 'none';
    toggleLocalMode();
    
    // Hide/show sections based on version
    const parcelSection = document.querySelector('section.form-section:has(#enableTrack17)');
    const aiAssistantSection = document.querySelector('section.form-section:has(#enableLlm)');
    const maxAudioSizeField = document.getElementById('section-maxAudioSizeMB');
    const allowedAudioMimeTypesField = document.getElementById('section-allowedAudioMimeTypes');
    const vapidSubSection = document.querySelector('.sub-section:has(#enableVapid)');
    const mtlsSection = document.getElementById('section-mtls-form');

    if (parcelSection) {
        parcelSection.style.display = isLegacy ? 'none' : 'block';
        if (isLegacy) {
            document.getElementById('enableTrack17').checked = false;
            toggleTrack17();
        }
    }

    if (aiAssistantSection) {
        aiAssistantSection.style.display = isLegacy ? 'none' : 'block';
        if (isLegacy) {
            document.getElementById('enableLlm').checked = false;
            toggleLlm();
            document.getElementById('enableStt').checked = false;
            toggleStt();
        }
    }

    if (maxAudioSizeField) {
        maxAudioSizeField.style.display = isLegacy ? 'none' : '';
    }

    if (allowedAudioMimeTypesField) {
        allowedAudioMimeTypesField.style.display = isLegacy ? 'none' : '';
    }

    if (vapidSubSection) {
        vapidSubSection.style.display = isLegacy ? 'none' : 'block';
        if (isLegacy) {
            document.getElementById('enableVapid').checked = false;
            toggleVapid();
        }
    }

    // Legacy versions have no CRON / NOTIF / WORKER / Kafka: nothing to secure with mTLS
    if (mtlsSection) {
        mtlsSection.style.display = isLegacy ? 'none' : 'block';
        if (isLegacy) {
            document.getElementById('enableMtls').checked = false;
            toggleMtls();
        }
    }
}

// Initialize form
function initializeForm() {
    // Initialize visible sections
    toggleSection('traefik');
    toggleTraefikTLS();
    toggleSection('mariadb');
    toggleSection('mqtt');
    initMimeTypes();
    
    // Add version change listener
    const versionSelect = document.getElementById('appVersion');
    if (versionSelect) {
        versionSelect.addEventListener('change', handleVersionChange);
        handleVersionChange(); // Initial call
    }
}

// File generation - Main entry point
function generateFiles() {
    const formData = new FormData(document.getElementById('configForm'));
    const config = collectConfig(formData);
    console.log('Configuration collected:', config);
    
    const dockerCompose = generateDockerCompose(config);
    const apiAppsettings = generateApiAppsettings(config);
    const notifAppsettings = generateNotifAppsettings(config);
    const cronAppsettings = generateCronAppsettings(config);
    const workerAppsettings = generateWorkerAppsettings(config);
    const envFile = generateEnvFile(config);
    const setupScript = generateSetupScript(config);
    const setupScriptWindows = generateSetupScriptWindows(config);
    const garageConfig = config.enableS3 && config.useS3 ? generateGarageConfig(config) : null;
    const mosquittoConfig = config.useMQTT ? generateMosquittoConfig(config) : null;
    const mosquittoPasswd = config.useMQTT ? generateMosquittoPasswd(config) : null;
    const mosquittoAcl = config.useMQTT ? generateMosquittoAcl(config) : null;
    const mtlsCertsScript = isMtlsEnabled(config) ? generateMtlsCertsScript(config) : null;
    
    const isLegacy = isLegacyVersion(config.appVersion);
    
    document.getElementById('dockerCompose').textContent = dockerCompose;
    document.getElementById('apiAppsettingsFile').textContent = apiAppsettings;
    
    // Hide/show service-specific configs based on version
    const notifSection = document.getElementById('notifAppsettingsFile').closest('.file-output');
    const cronSection = document.getElementById('cronAppsettingsFile').closest('.file-output');
    const workerSection = document.getElementById('workerAppsettingsFile').closest('.file-output');
    
    if (isLegacy) {
        if (notifSection) notifSection.style.display = 'none';
        if (cronSection) cronSection.style.display = 'none';
        if (workerSection) workerSection.style.display = 'none';
    } else {
        if (notifSection) notifSection.style.display = 'block';
        if (cronSection) cronSection.style.display = 'block';
        if (workerSection) workerSection.style.display = 'block';
        document.getElementById('notifAppsettingsFile').textContent = notifAppsettings;
        document.getElementById('cronAppsettingsFile').textContent = cronAppsettings;
        document.getElementById('workerAppsettingsFile').textContent = workerAppsettings;
    }
    
    document.getElementById('envFile').textContent = envFile;
    document.getElementById('setupScript').textContent = setupScript;
    document.getElementById('setupScriptWindows').textContent = setupScriptWindows;

    // Show or hide garage.toml file
    const garageConfigSection = document.getElementById('garageConfigSection');
    if (garageConfig) {
        document.getElementById('garageConfigFile').textContent = garageConfig;
        garageConfigSection.classList.remove('hidden');
    } else {
        garageConfigSection.classList.add('hidden');
    }
    
    // Show or hide mosquitto files
    const mosquittoConfigSection = document.getElementById('mosquittoConfigSection');
    const mosquittoPasswdSection = document.getElementById('mosquittoPasswdSection');
    const mosquittoAclSection = document.getElementById('mosquittoAclSection');
    if (mosquittoConfig) {
        document.getElementById('mosquittoConfigFile').textContent = mosquittoConfig;
        document.getElementById('mosquittoPasswdFile').textContent = mosquittoPasswd;
        document.getElementById('mosquittoAclFile').textContent = mosquittoAcl;
        mosquittoConfigSection.classList.remove('hidden');
        mosquittoPasswdSection.classList.remove('hidden');
        mosquittoAclSection.classList.remove('hidden');
    } else {
        mosquittoConfigSection.classList.add('hidden');
        mosquittoPasswdSection.classList.add('hidden');
        mosquittoAclSection.classList.add('hidden');
    }
    
    // Show or hide the mTLS certificate script
    const mtlsCertsScriptSection = document.getElementById('mtlsCertsScriptSection');
    if (mtlsCertsScript) {
        document.getElementById('mtlsCertsScriptFile').textContent = mtlsCertsScript;
        mtlsCertsScriptSection.classList.remove('hidden');
    } else {
        mtlsCertsScriptSection.classList.add('hidden');
    }

    document.getElementById('appUrl').textContent = config.frontUrlObj.toString();
    
    document.getElementById('result').classList.remove('hidden');
    document.getElementById('result').scrollIntoView({ behavior: 'smooth', block: 'start' });
}
