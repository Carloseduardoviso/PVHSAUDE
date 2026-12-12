(() => {
    'use strict';
    const form = document.getElementById('carteirinha-form');
    const send = document.getElementById('checkout-submit');
    if (!form || !send) return;
    const status = document.getElementById('checkout-status');
    const link = document.getElementById('checkout-link');
    const resume = document.getElementById('checkout-resume');
    const notice = document.getElementById('checkout-review-notice');
    const parcelaBox = document.getElementById('parcelamento-previa');
    const parcelaSelect = document.getElementById('parcelamento-previa-opcoes');
    const parcelaStatus = document.getElementById('parcelamento-previa-status');
    const pix = document.getElementById('checkout-pix');
    const qr = document.getElementById('checkout-pix-qr');
    const pixCode = document.getElementById('checkout-pix-code');
    const boleto = document.getElementById('checkout-boleto');
    const boletoCode = document.getElementById('checkout-boleto-code');
    const copied = document.getElementById('checkout-status');
    const safeCopy = async (value) => {
        if (!value || !navigator.clipboard || !window.isSecureContext) {
            copied.textContent = 'Selecione o codigo e copie manualmente.';
            return;
        }
        try { await navigator.clipboard.writeText(value); copied.textContent = 'Codigo copiado.'; }
        catch { copied.textContent = 'Selecione o codigo e copie manualmente.'; }
    };
    document.getElementById('checkout-copy-pix').addEventListener('click', () => safeCopy(pixCode.value));
    document.getElementById('checkout-copy-boleto').addEventListener('click', () => safeCopy(boletoCode.value));
    const tokenKey = 'pvhsaude:checkout-sandbox:token';
    let token = sessionStorage.getItem(tokenKey);
    function limparInstrucaoAnterior() {
        link.hidden = true;
        link.removeAttribute('href');
        pix.hidden = true;
        boleto.hidden = true;
        qr.hidden = true;
        qr.removeAttribute('src');
        pixCode.value = '';
        boletoCode.value = '';
    }
    form.querySelectorAll('[name="pagamento"]').forEach(input => input.addEventListener('change', () => {
        limparInstrucaoAnterior();
        if (token) status.textContent = 'Forma de pagamento alterada. Consulte a solicitação existente antes de tentar gerar outra cobrança.';
    }));
    notice.textContent = 'Ambiente de homologação: seus dados serão enviados somente se solicitar o teste. Nenhum pagamento real será efetuado.';
    resume.hidden = !token;
    const field = name => form.elements.namedItem(name);
    let cotacaoSequencia = 0;
    const brl = value => Number(value).toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
    async function atualizarPreviaParcelamento() {
        const seq = ++cotacaoSequencia;
        if (!parcelaBox || !parcelaSelect || !parcelaStatus) return;
        parcelaBox.hidden = true;
        parcelaSelect.replaceChildren();
        const pagamento = form.querySelector('input[name="pagamento"]:checked')?.value || '';
        const planoId = field('planoId')?.value || '';
        if (!pagamento.toLocaleLowerCase('pt-BR').includes('cr') || !/^[a-f0-9-]{36}$/i.test(planoId))
            return;
        try {
            const resposta = await fetch('/Carteirinha/CotarParcelamento?planoId=' + encodeURIComponent(planoId), {
                method: 'GET', credentials: 'same-origin', cache: 'no-store'
            });
            if (seq !== cotacaoSequencia || !resposta.ok) return;
            const cotacao = await resposta.json();
            if (!cotacao.apenasCotacao || !Array.isArray(cotacao.opcoes) || cotacao.opcoes.length === 0)
                return;
            const opcoes = cotacao.opcoes.filter(x => Number.isInteger(x.quantidade) &&
                x.quantidade >= 1 && x.quantidade <= 12 && Number.isFinite(x.valorTotal));
            for (const opcao of opcoes) {
                const item = document.createElement('option');
                item.value = String(opcao.quantidade);
                item.textContent = opcao.quantidade + 'x de ' + brl(opcao.valorParcela) +
                    (opcao.acrescimo > 0 ? ' (com acrescimo)' : ' (sem juros)');
                parcelaSelect.appendChild(item);
            }
            if (!opcoes.length) return;
            const exibirTotal = () => {
                const selecionada = opcoes.find(x => String(x.quantidade) === parcelaSelect.value);
                if (selecionada) {
                    parcelaStatus.textContent = 'Valor total simulado: ' + brl(selecionada.valorTotal) +
                        '. Ultima parcela: ' + brl(selecionada.valorUltimaParcela) +
                        '. Taxas operacionais: responsabilidade do ' +
                        (selecionada.responsavelTaxas === 'Recebedor' ? 'recebedor' : 'comprador') +
                        '. Emissao parcelada ainda indisponivel.';
                }
            };
            parcelaSelect.onchange = exibirTotal;
            parcelaBox.hidden = false;
            exibirTotal();
        } catch {
            // Falha fechada: nunca simular valores inventados pelo navegador.
        }
    }
    form.querySelectorAll('[name="pagamento"]').forEach(x => x.addEventListener('change', atualizarPreviaParcelamento));
    field('planoId')?.addEventListener('change', atualizarPreviaParcelamento);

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
        limparInstrucaoAnterior();
        if (result.meio === 'PIX' && typeof result.pixCopiaCola === 'string' &&
            result.pixCopiaCola.length > 0 && result.pixCopiaCola.length <= 4096) {
            pixCode.value = result.pixCopiaCola;
            pix.hidden = false;
            if (typeof result.pixQrCodeBase64 === 'string' &&
                result.pixQrCodeBase64.length > 0 && result.pixQrCodeBase64.length <= 100000 &&
                /^[A-Za-z0-9+/]+={0,2}$/.test(result.pixQrCodeBase64)) {
                qr.src = 'data:image/png;base64,' + result.pixQrCodeBase64;
                qr.hidden = false;
            }
        }
        if (result.meio === 'BOLETO' && result.linhaDigitavel &&
            /^[\d. -]{1,100}$/.test(result.linhaDigitavel)) {
            boletoCode.value = result.linhaDigitavel;
            boleto.hidden = false;
        }
        if (result.urlPagamento) {
            const url = new URL(result.urlPagamento);
            const faturaCartao = result.meio !== 'CREDIT_CARD' ||
                (url.pathname.startsWith('/i/') &&
                    /^[A-Za-z0-9_-]{4,256}$/.test(url.pathname.slice(3)) &&
                    !url.search && !url.hash);
            if (url.protocol === 'https:' && url.hostname === 'sandbox.asaas.com' &&
                !url.username && !url.password && (url.port === '' || url.port === '443') &&
                faturaCartao) {
                link.href = url.href;
                link.hidden = false;
            }
        }
    }
    send.addEventListener('click', async () => {
        send.disabled = true;
        status.textContent = 'Registrando solicitação no ambiente de testes...';
        limparInstrucaoAnterior();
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
