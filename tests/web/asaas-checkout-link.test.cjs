const assert = require('node:assert/strict');
const { seguro } = require('../../src/Web/wwwroot/js/checkout-asaas-link.js');
const prod = 'https://www.asaas.com/i/fatura_ficticia';
const sandbox = 'https://sandbox.asaas.com/i/fatura_ficticia';
let passes = 0;
for (const meio of ['PIX','BOLETO','CREDIT_CARD']) {
    assert.equal(seguro('Production','Production',prod,meio),prod); passes++;
}
assert.equal(seguro('Production','Production','https://asaas.com/i/fatura_ficticia','PIX'),'https://asaas.com/i/fatura_ficticia'); passes++;
assert.equal(seguro('Sandbox','Sandbox',sandbox,'CREDIT_CARD'),sandbox); passes++;
for (const [expected,received,url] of [
    ['Production',null,prod],['Production','Sandbox',prod],['Sandbox','Production',sandbox],
    ['Sandbox','Sandbox',prod],['Production','Production',sandbox],['Unknown','Unknown',prod],
    ['Production','Production','https://www.asaas.com.evil.invalid/i/fatura'],
    ['Production','Production','https://www.asaas.com:443/i/fatura'],
    ['Production','Production','https://user@www.asaas.com/i/fatura'],
    ['Production','Production','https://www.asaas.com/i/fatura?x=1'],
    ['Production','Production','https://www.asaas.com/i/fatura#x'],
    ['Production','Production','https://www.asaas.com/i/fatura%2Fteste'],
    ['Production','Production','https://www.asaas.com/i/../fatura'],
    ['Production','Production','http://www.asaas.com/i/fatura'],
    ['Production','Production','javascript:alert(1)']
]) {
    assert.equal(seguro(expected,received,url,'PIX'),null); passes++;
}
console.log('PASS: '+passes+' checks da UI local sem navegacao');