(() => {
    const imprimir = document.getElementById('imprimir-carteirinha');
    const pdf = document.getElementById('baixar-carteirinha-pdf');
    const abrirImpressao = () => window.print();
    imprimir?.addEventListener('click', abrirImpressao);
    pdf?.addEventListener('click', abrirImpressao);
})();
