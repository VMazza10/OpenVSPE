using OpenVSPE.Core.Impressora;

namespace OpenVSPE.Core.Models
{
    /// <summary>
    /// Informações de status de um canal para transporte via IPC.
    /// </summary>
    public class ChannelStatusInfo
    {
        public ChannelStatus Status { get; set; }
        public string? Erro { get; set; }
        public int Conexoes { get; set; }

        /// <summary>Só para canais Printer: problema confirmado da impressora (Nenhum se está tudo bem).</summary>
        public ProblemaImpressora Impressora { get; set; }

        /// <summary>Só para canais Printer: últimos passos do vigia (destravar, reimprimir, Spooler...), para o log da tela.</summary>
        public List<EventoImpressora>? EventosImpressora { get; set; }
    }
}
