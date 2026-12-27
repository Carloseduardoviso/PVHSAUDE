(function(root, factory) {
    'use strict';
    const api = factory();
    if (typeof module === 'object' && module.exports) module.exports = api;
    else root.PvhAsaasCheckoutLink = api;
})(globalThis, function() {
    'use strict';
    const id = /^[A-Za-z0-9_-]{4,256}$/;
    function seguro(esperado, recebido, texto, meio) {
        if (!['Sandbox','Production'].includes(esperado) || esperado !== recebido ||
            !['PIX','BOLETO','CREDIT_CARD'].includes(meio) || typeof texto !== 'string' ||
            texto.length > 2048 || /[\u0000-\u001f\u007f\\]/.test(texto)) return null;
        if (esperado === 'Production') {
            const prefixo = ['https://www.asaas.com/i/','https://asaas.com/i/'].find(p => texto.startsWith(p));
            return prefixo && id.test(texto.slice(prefixo.length)) ? texto : null;
        }
        let url;
        try { url = new URL(texto); } catch { return null; }
        if (url.protocol !== 'https:' || url.hostname !== 'sandbox.asaas.com' ||
            url.username || url.password || (url.port && url.port !== '443')) return null;
        if (meio === 'CREDIT_CARD' && (!url.pathname.startsWith('/i/') || !id.test(url.pathname.slice(3)) || url.search || url.hash))
            return null;
        return url.href;
    }
    return { seguro };
});