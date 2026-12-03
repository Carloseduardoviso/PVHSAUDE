(() => {
    const video = document.getElementById("leitor"), status = document.getElementById("camera-status");
    const abrir = document.getElementById("camera"), parar = document.getElementById("parar");
    let stream, ativo = false, geracao = 0;
    function fechar() {
        geracao++; ativo = false;
        stream?.getTracks().forEach(t => t.stop()); stream = null;
        video.srcObject = null; video.hidden = true; parar.hidden = true; abrir.disabled = false;
    }
    parar.addEventListener("click", fechar);
    window.addEventListener("pagehide", fechar);
    abrir.addEventListener("click", async () => {
        if (!window.BarcodeDetector || !navigator.mediaDevices?.getUserMedia) {
            status.textContent = "Câmera QR não suportada neste navegador. Utilize um leitor externo.";
            return;
        }
        abrir.disabled = true; parar.hidden = false;
        const atual = ++geracao;
        try {
            const detector = new BarcodeDetector({formats:["qr_code"]});
            const camera = await navigator.mediaDevices.getUserMedia({video:{facingMode:{ideal:"environment"}},audio:false});
            if (atual !== geracao) { camera.getTracks().forEach(t => t.stop()); return; }
            stream = camera; video.srcObject = stream; video.hidden = false;
            await video.play(); if (atual !== geracao) return;
            ativo = true; status.textContent = "Aponte a câmera para o QR Code.";
            async function ler() {
                if (!ativo || atual !== geracao) return;
                try {
                    const codigos = await detector.detect(video);
                    if (!ativo || atual !== geracao) return;
                    if (codigos.length && codigos[0].rawValue.length <= 4096) {
                        document.getElementById("token").value = codigos[0].rawValue;
                        fechar(); status.textContent = "Código lido. Confirme em Validar carteirinha."; return;
                    }
                    setTimeout(ler, 250);
                } catch { if (atual === geracao) { fechar(); status.textContent = "Falha na leitura. Utilize um leitor externo."; } }
            }
            ler();
        } catch { if (atual === geracao) { fechar(); status.textContent = "Não foi possível acessar a câmera."; } }
    });
})();
