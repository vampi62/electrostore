// Copy to clipboard
function copyToClipboard(elementId) {
    const text = document.getElementById(elementId).textContent;
    navigator.clipboard.writeText(text).then(() => {
        const button = event.target;
        const originalText = button.textContent;
        button.textContent = 'Copied!';
        button.style.background = '#059669';
        
        setTimeout(() => {
            button.textContent = originalText;
            button.style.background = '';
        }, 2000);
    });
}

// Show/Hide password field
function togglePasswordVisibility(fieldId) {
    const field = document.getElementById(fieldId);
    const button = event.target;
    
    if (field.type === 'password') {
        field.type = 'text';
        button.textContent = 'Hide';
    } else {
        field.type = 'password';
        button.textContent = 'Show';
    }
}

// Convert string to camelCase
function toCamelCase(str) {
  return str.replace(/(?:^\w|[A-Z]|\b\w)/g, function(word, index) {
    return index === 0 ? word.toLowerCase() : word.toUpperCase();
  }).replace(/\s+/g, '');
}

// Convert string to snake_case
function toSnakeCase(str) {
    return str.replace(/\s+/g, '_').toLowerCase();
}

// Download file
function downloadFile(filename, elementId) {
    const text = document.getElementById(elementId).textContent;
    const blob = new Blob([text], { type: 'text/plain' });
    const url = window.URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    window.URL.revokeObjectURL(url);
    document.body.removeChild(a);
}

// Download all files as ZIP
async function downloadAllAsZip() {
    // Dynamically import JSZip from CDN
    if (typeof JSZip === 'undefined') {
        const script = document.createElement('script');
        script.src = 'https://cdnjs.cloudflare.com/ajax/libs/jszip/3.10.1/jszip.min.js';
        document.head.appendChild(script);
        
        await new Promise((resolve) => {
            script.onload = resolve;
        });
    }
    
    const zip = new JSZip();
    
    // Detect if legacy version
    const versionSelect = document.getElementById('appVersion');
    const version = versionSelect ? versionSelect.value : 'latest';
    const isLegacy = isLegacyVersion(version);
    
    // Add main files
    zip.file('docker-compose.yml', document.getElementById('dockerCompose').textContent);
    zip.file('.env', document.getElementById('envFile').textContent);
    zip.file('setup.sh', document.getElementById('setupScript').textContent);
    zip.file('setup.ps1', document.getElementById('setupScriptWindows').textContent);
    
    // Create config folders and add appsettings.json files
    zip.folder('config/api');
    zip.file('config/api/appsettings.json', document.getElementById('apiAppsettingsFile').textContent);
    
    // Only add modern service configs if not legacy
    if (!isLegacy) {
        zip.folder('config/notif');
        zip.file('config/notif/appsettings.json', document.getElementById('notifAppsettingsFile').textContent);
        zip.folder('config/cron');
        zip.file('config/cron/appsettings.json', document.getElementById('cronAppsettingsFile').textContent);
        zip.folder('config/worker');
        zip.file('config/worker/appsettings.json', document.getElementById('workerAppsettingsFile').textContent);
    }
    
    // Add garage.toml if present
    const garageConfigSection = document.getElementById('garageConfigSection');
    if (!garageConfigSection.classList.contains('hidden')) {
        zip.folder('config/garage');
        zip.file('config/garage/garage.toml', document.getElementById('garageConfigFile').textContent);
    }
    
    // Add MQTT files if present
    const mosquittoConfigSection = document.getElementById('mosquittoConfigSection');
    if (!mosquittoConfigSection.classList.contains('hidden')) {
        zip.folder('config/mosquitto');
        zip.file('config/mosquitto/mosquitto.conf', document.getElementById('mosquittoConfigFile').textContent);
        zip.file('config/mosquitto/mosquitto.passwd', document.getElementById('mosquittoPasswdFile').textContent);
        zip.file('config/mosquitto/mosquitto.acl', document.getElementById('mosquittoAclFile').textContent);
    }
    
    // Add the mTLS certificate script if present (setup.sh runs it to fill config/certs)
    const mtlsCertsScriptSection = document.getElementById('mtlsCertsScriptSection');
    const withMtls = mtlsCertsScriptSection && !mtlsCertsScriptSection.classList.contains('hidden');
    if (withMtls) {
        zip.file('generate-mtls-certs.sh', document.getElementById('mtlsCertsScriptFile').textContent, { unixPermissions: 0o100755 });
        zip.folder('config/certs');
    }

    // Add README
    zip.file('README.md', generateReadme(isLegacy, withMtls));
    
    // Generate ZIP
    const content = await zip.generateAsync({ type: 'blob', platform: 'UNIX' });
    
    // Download
    const url = window.URL.createObjectURL(content);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'electrostore.zip';
    document.body.appendChild(a);
    a.click();
    window.URL.revokeObjectURL(url);
    document.body.removeChild(a);
}

// Check if version is legacy (1.0.0 to 1.2.x)
function isLegacyVersion(version) {
    if (!version || version === 'latest' || version === 'local') {
        return false;
    }
    
    // Parse version (format: v1.2.3 or 1.2.3)
    const versionMatch = version.match(/^v?(\d+)\.(\d+)\.(\d+)/);
    if (!versionMatch) {
        return false;
    }
    
    const major = parseInt(versionMatch[1]);
    const minor = parseInt(versionMatch[2]);
    
    // Legacy versions are 1.0.x, 1.1.x, 1.2.x
    return major === 1 && minor <= 2;
}
