(() => {
    'use strict';
    const form = document.getElementById('carteirinha-form');
    const send = document.getElementById('checkout-submit');
    if (!form || !send) return;
    const ambiente = send.dataset.ambiente;
    if (!["Sandbox","Production"].includes(ambiente) || !globalThis.PvhAsaasCheckoutLink) {send.disabled=true;return;}
    const real = ambiente === "Production";
    const status = document.getElementById('checkout-status');
    const link = document.getElementById('checkout-link');
    const resume = document.getElementById('checkout-resume');
    const notice = document.getElementById('checkout-review-notice');
    const parcelaBox = document.getElementById('parcelamento-previa');
    const parcelaSelect = document.getElementById('parcelamento-previa-opcoes');
    const parcelaStatus = document.getElementById('parcelamento-previa-status');
    const aceiteBox = document.getElementById('parcelamento-aceite-box');
    const aceiteParcela = document.getElementById('parcelamento-aceite');
    let ofertasParceladas = [];
    let emissaoParceladaLiberada = false;
    let versaoPoliticaCotacao = null;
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
    const tokenKey = 'pvhsaude:checkout-' + ambiente.toLowerCase() + ':token';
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
    notice.textContent = real ? 'Ambiente Production: a confirmacao solicita uma cobranca real. Revise os dados.' : 'Ambiente de homologacao: nenhum pagamento real sera efetuado.';
    resume.hidden = !token;
    const field = name => form.elements.namedItem(name);
    let cotacaoSequencia = 0;
    const brl = value => Number(value).toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
    async function atualizarPreviaParcelamento() {
        const seq = ++cotacaoSequencia;
        if (!parcelaBox || !parcelaSelect || !parcelaStatus) return;
        parcelaBox.hidden = true;
        parcelaSelect.replaceChildren();
        ofertasParceladas = [];
        emissaoParceladaLiberada = false;
        versaoPoliticaCotacao = null;
        if (aceiteBox) aceiteBox.hidden = true;
        if (aceiteParcela) aceiteParcela.checked = false;
        if (real) return;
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
            emissaoParceladaLiberada = cotacao.emissaoParceladaDisponivel === true &&
                typeof cotacao.versaoPolitica === 'string' &&
                cotacao.versaoPolitica.length > 0 && cotacao.versaoPolitica.length <= 80;
            versaoPoliticaCotacao = emissaoParceladaLiberada ? cotacao.versaoPolitica : null;
            // A vista usa a cobranca avulsa e seu preco-base, nao a tabela de
            // repasse de tarifas do parcelamento, que pode incluir acrescimo em 1x.
            const avista = Number(cotacao.valorBase);
            if (!Number.isFinite(avista) || avista <= 0) return;
            const opcoes = [{
                quantidade: 1, valorTotal: avista, valorParcela: avista,
                valorUltimaParcela: avista, acrescimo: 0, responsavelTaxas: 'Recebedor'
            }, ...cotacao.opcoes.filter(x => Number.isInteger(x.quantidade) &&
                x.quantidade >= 2 && x.quantidade <= 12 && Number.isFinite(x.valorTotal))];
            for (const opcao of opcoes) {
                const item = document.createElement('option');
                item.value = String(opcao.quantidade);
                item.disabled = opcao.quantidade > 1 && !emissaoParceladaLiberada;
                item.textContent = opcao.quantidade + 'x de ' + brl(opcao.valorParcela) +
                    (opcao.acrescimo > 0 ? ' (com acrescimo)' : ' (sem juros)');
                parcelaSelect.appendChild(item);
            }
            if (!opcoes.length) return;
            ofertasParceladas = opcoes;
            const exibirTotal = () => {
                if (aceiteParcela) aceiteParcela.checked = false;
                const exigeAceite = emissaoParceladaLiberada && Number(parcelaSelect.value) > 1;
                if (aceiteBox) aceiteBox.hidden = !exigeAceite;
                const selecionada = opcoes.find(x => String(x.quantidade) === parcelaSelect.value);
                if (selecionada) {
                    parcelaStatus.textContent = 'Valor original: ' + brl(avista) +
                        '. Juros incluidos: ' + brl(selecionada.valorJuros || 0) +
                        '. Tarifas repassadas: ' + brl(selecionada.valorTarifas || 0) +
                        '. Valor total: ' + brl(selecionada.valorTotal) +
                        '. Ultima parcela: ' + brl(selecionada.valorUltimaParcela) +
                        '. Taxas operacionais a cargo do ' +
                        (selecionada.responsavelTaxas === 'Recebedor' ? 'recebedor' : 'comprador') +
                        (selecionada.quantidade > 1
                            ? emissaoParceladaLiberada
                                ? '. Confira e aceite o total antes de solicitar a cobrança Sandbox.'
                                : '. Emissão parcelada ainda indisponível.'
                            : '. Pagamento à vista pelo link seguro do Asaas.');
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
    function dadosEmissao() {
        const forma = meio();
        if (forma !== 'CREDIT_CARD') return { meio: forma };
        const escolhida = ofertasParceladas.find(
            x => String(x.quantidade) === parcelaSelect?.value);
        if (!escolhida || escolhida.quantidade === 1)
            return { meio: 'CREDIT_CARD' };
        if (!emissaoParceladaLiberada || !versaoPoliticaCotacao || !aceiteParcela?.checked)
            throw new Error('Confirme a cotacao atualizada e o valor total antes de prosseguir.');
        return { meio: 'CREDIT_CARD',
            quantidadeParcelas: escolhida.quantidade,
            valorTotalAceito: escolhida.valorTotal,
            versaoPoliticaAceita: versaoPoliticaCotacao };
    }
    async function request(action, method, data) {
        const headers = {
            'X-Checkout-Token': token,
            'X-Checkout-Environment': ambiente,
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
                : 'Nao foi possivel acessar o checkout.';
            throw new Error(message);
        }
        return response.json();
    }
    function show(result) {
        limparInstrucaoAnterior();
        if (!result || result.ambienteAsaas !== ambiente) {status.textContent="Ambiente do checkout divergente.";return;}
        status.textContent = result.quantidadeParcelas > 1
            ? 'Proposta de ' + result.quantidadeParcelas + ' parcelas, total ' +
                brl(result.valor) + '. A confirmação depende do Asaas Sandbox.'
            : result.status === 'PagamentoEfetuado'
            ? 'Pagamento confirmado. A emissão da carteirinha depende da validação cadastral.'
            : 'Solicitação registrada. A confirmação depende do Asaas e não ocorre ao abrir o link.';
        limparInstrucaoAnterior();
        if (!real && result.meio === 'PIX' && typeof result.pixCopiaCola === 'string' &&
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
        if (!real && result.meio === 'BOLETO' && result.linhaDigitavel &&
            /^[\d. -]{1,100}$/.test(result.linhaDigitavel)) {
            boletoCode.value = result.linhaDigitavel;
            boleto.hidden = false;
        }
        const url = globalThis.PvhAsaasCheckoutLink.seguro(ambiente,result.ambienteAsaas,result.urlPagamento,result.meio);
        if (url) {
            link.href = url;
            link.hidden = false;
        }
    }
    send.addEventListener('click', async () => {
        send.disabled = true;
        status.textContent = real ? 'Registrando solicitacao de pagamento...' : 'Registrando solicitacao no ambiente de testes...';
        limparInstrucaoAnterior();
        try {
            // Exigir aceite do preco antes mesmo de criar a solicitacao.
            const escolha = dadosEmissao();
            if (!token) {
                token = newToken();
                sessionStorage.setItem(tokenKey, token);
            }
            await request('CriarCheckout', 'POST', pedido());
            resume.hidden = false;
            status.textContent = real ? 'Preparando cobranca real...' : 'Preparando cobranca de teste...';
            show(await request('EmitirCheckout', 'POST', escolha));
            notice.textContent = real ? 'Pedido registrado. Nao comprova quitacao nem ativa carteirinha.' : 'Pedido de homologacao registrado. Nao ativa carteirinha.';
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
