namespace OpenVSPE.Core.Impressora
{
    /// <summary>
    /// Um trabalho na fila da impressora do Windows.
    /// </summary>
    /// <param name="Id">Número do trabalho no Spooler.</param>
    /// <param name="Status">Bits JOB_STATUS_* do Windows.</param>
    /// <param name="EnviadoUtc">Quando o trabalho entrou na fila (UTC).</param>
    public readonly record struct TrabalhoNaFila(int Id, uint Status, DateTime EnviadoUtc);

    /// <summary>
    /// Retrato da impressora e da fila num instante. Montado a partir da API do Spooler.
    /// </summary>
    public sealed class FotoImpressora
    {
        /// <summary>Falso quando o Spooler está parado ou não respondeu.</summary>
        public bool SpoolerRespondendo { get; init; } = true;

        /// <summary>Bits PRINTER_STATUS_* do Windows.</summary>
        public uint Status { get; init; }

        /// <summary>Bits PRINTER_ATTRIBUTE_* do Windows.</summary>
        public uint Atributos { get; init; }

        public IReadOnlyList<TrabalhoNaFila> Trabalhos { get; init; } = Array.Empty<TrabalhoNaFila>();
    }
}
