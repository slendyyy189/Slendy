chrome.storage.local.get('installed').then(r => { document.title = 'options ' + (r.installed ? 'storage' : 'nostorage'); });
