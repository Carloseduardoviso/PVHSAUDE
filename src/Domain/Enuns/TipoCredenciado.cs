using System.ComponentModel.DataAnnotations;
namespace PVHSAUDE.Domain.Enuns
{
    public enum TipoCredenciado
    {
        [Display(Name = "Clínica terapêutica Parceiras")] Clinica = 1,
        [Display(Name = "Clínica Médica e Especialidade")] Laboratorio = 2,
        [Display(Name = "Laboratório e Exames")] Hospital = 3,
        [Display(Name = "Exames e Imagens")] CentroDiagnostico = 4,
        [Display(Name = "Odontologia")] Farmacia = 5,
        [Display(Name = "Clínicas Populares")] ClinicasPopulares = 6,
        [Display(Name = "Estética & Beleza")] EsteticaBeleza = 14,
        [Display(Name = "Academia")] Academia = 7,
        [Display(Name = "Futebol")] Futebol = 8,
        [Display(Name = "Natação")] Natacao = 9,
        [Display(Name = "Ótica")] Otica = 10,
        [Display(Name = "Roupa Esportiva")] RoupaEsportiva = 11,
        [Display(Name = "Clínica terapêutica credenciada")] ClinicaTerapeuticaCredenciada = 12,
        [Display(Name = "Empresa beneficiada")] EmpresaBeneficiada = 13, [Display(Name = "Menu personalizado")] MenuPersonalizado = 15
    }
}
