(() => {
    'use strict';
    const form = document.getElementById('carteirinha-form');
    const send = document.getElementById('checkout-submit');
    if (!form || !send) return;
    const status = document.getElementById('checkout-status');
    const link = document.getElementById('checkout-link');
    const resume = document.getElementById('checkout-resume');
    const notice = document.getElementById('checkout-review-notice');
    const tokenKey = 'pvhsaude:checkout-sandbox:token';
    let token = sessionStorage.getItem(tokenKey);
    notice.textContent = 'Ambiente de homologação: seus dados serão enviados somente se solicitar o teste. Nenhum pagamento real será efetuado.';
    resume.hidden = !token;
    const field = name => form.elements.namedItem(name);

    function newToken() {
        const bytes = new Uint8Array(32);
        window.crypto.getRandomValues(bytes);
        return Array.from(bytes, byte => byte.toString(16).padStart(2, '0')).join('').toUpperCase();
    }
    function pedido() {
        const endereco = ['rua', 'numero', 'bairro', 'cidade', 'uf', 'cep', 'complemento']
            .map(name => field(name).value.trim()).filter(Boolean).join(', ');
        const dependentes = document.getElementById('incluir-dependentes').checked
            ? [...document.querySelectorAll('#dependentes-carteirinha-lista .carteirinha-dependent')]
                .map(element => Object.fromEntries(
                    ['nome', 'cpf', 'nascimento', 'parentesco']
                        .map(name => [name, element.querySelector('[data-dependent="' + name + '"]').value])))
            : [];
        return {
            nome: field('nome').value.trim(), email: field('email').value.trim(),
            telefone: field('telefone').value.trim(), cpf: field('cpf').value.trim(),
            dataNascimento: field('dataNascimento').value,
            planoId: field('planoId').value, endereco,
            quantidadeDependentes: dependentes.length,
            dependentes: JSON.stringify(dependentes)
        };
    }
    function meio() {
        const valor = form.querySelector('input[name=pagamento]:checked')?.value;
        return valor === 'Boleto' ? 'BOLETO' :
            valor === 'Cartão de crédito' ? 'CREDIT_CARD' : 'PIX';
    }
    async function request(action, method, data) {
        const headers = {
            'X-Checkout-Token': token,
            'RequestVerificationToken': form.querySelector('input[name="__RequestVerificationToken"]').value
        };
        if (data !== undefined) headers['Content-Type'] = 'application/json';
        const response = await fetch('/Carteirinha/' + action, {
            method, headers, credentials: 'same-origin', cache: 'no-store',
            body: data === undefined ? undefined : JSON.stringify(data)
        });
        if (!response.ok) {
            const message = response.status === 409
                ? 'Solicitação existente ou aguardando conciliação. Consulte seu pedido antes de tentar novamente.'
                : response.status === 429 ? 'Muitas tentativas. Tente novamente mais tarde.'
                : 'Não foi possível acessar o checkout de homologação.';
            throw new Error(message);
        }
        return response.json();
    }
    function show(result) {
        status.textContent = result.status === 'PagamentoEfetuado'
            ? 'Pagamento confirmado. A emissão da carteirinha depende da validação cadastral.'
            : 'Solicitação registrada. A confirmação depende do Asaas e não ocorre ao abrir o link.';
        link.hidden = true;
        link.removeAttribute('href');
        if (result.urlPagamento) {
            const url = new URL(result.urlPagamento);
            if (url.protocol === 'https:' && url.hostname === 'sandbox.asaas.com' &&
                !url.username && !url.password && (url.port === '' || url.port === '443')) {
                link.href = url.href;
                link.hidden = false;
            }
        }
    }
    send.addEventListener('click', async () => {
        send.disabled = true;
        status.textContent = 'Registrando solicitação no ambiente de testes...';
        link.hidden = true;
        try {
            if (!token) {
                token = newToken();
                sessionStorage.setItem(tokenKey, token);
            }
            await request('CriarCheckout', 'POST', pedido());
            resume.hidden = false;
            status.textContent = 'Preparando a cobrança de teste...';
            show(await request('EmitirCheckout', 'POST', { meio: meio() }));
            notice.textContent = 'Pedido de homologação registrado. Não ativa carteirinha nem substitui a validação cadastral.';
        } catch (error) {
            status.textContent = error.message;
        } finally {
            send.disabled = false;
        }
    });
    resume.addEventListener('click', async () => {
        resume.disabled = true;
        try {
            show(await request('ConsultarCheckout', 'GET'));
        } catch (error) {
            status.textContent = error.message;
        } finally {
            resume.disabled = false;
        }
    });
})();
