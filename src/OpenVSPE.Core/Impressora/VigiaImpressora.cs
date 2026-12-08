namespace OpenVSPE.Core.Impressora
{
    /// <summary>
    /// Decide quando avisar e o que fazer sozinho com a impressora.
    /// <list type="bullet">
    /// <item>Um problema só conta depois de ficar seguido por <see cref="TempoConfirmacao"/> (evita aviso falso).</item>
    /// <item>Offline, sem papel e erro: só avisa. Reiniciar o Spooler não resolve e apagaria os impressos.</item>
    /// <item>Fila travada: primeiro manda reimprimir (até <see cref="MaxReimpressoes"/> vezes, sem apagar nada).
    /// Se continuar travada, reinicia o Spooler (limpa a fila) e o canal reenvia o impresso guardado.</item>
    /// <item>Spooler parado: reinicia o Spooler.</item>
    /// <item>No máximo <see cref="MaxReiniciosPorHora"/> reinícios do Spooler por hora. Passou disso, desiste e avisa.</item>
    /// </list>
    /// </summary>
    public sealed class VigiaImpressora
    {
        private readonly Queue<DateTime> _reinicios = new();
        private ProblemaImpressora _problema = ProblemaImpressora.Nenhum;
        private DateTime _desde;
        private DateTime? _ultimaAcao;
        private int _reimpressoes;
        private bool _desistiu;

        public TimeSpan TempoConfirmacao { get; init; } = TimeSpan.FromSeconds(15);
        public TimeSpan IntervaloEntreAcoes { get; init; } = TimeSpan.FromSeconds(30);
        public TimeSpan TempoFilaTravada { get; init; } = AvaliadorImpressora.TempoFilaTravadaPadrao;
        public int MaxReimpressoes { get; init; } = 2;
        public int MaxReiniciosPorHora { get; init; } = 3;

        /// <summary>Reimpressões já pedidas para o travamento atual.</summary>
        public int ReimpressoesFeitas => _reimpressoes;

        /// <summary>Reinícios do Spooler feitos na última hora (contados na última verificação).</summary>
        public int ReiniciosNaUltimaHora => _reinicios.Count;

        /// <summary>Verdadeiro quando o limite de tentativas acabou e o problema continua.</summary>
        public bool Desistiu => _desistiu;

        public DecisaoImpressora Verificar(FotoImpressora foto, DateTime agoraUtc, bool recuperarSozinho)
        {
            var problema = AvaliadorImpressora.Avaliar(foto, agoraUtc, TempoFilaTravada);

            while (_reinicios.Count > 0 && agoraUtc - _reinicios.Peek() >= TimeSpan.FromHours(1))
                _reinicios.Dequeue();

            if (problema != _problema)
            {
                _problema = problema;
                _desde = agoraUtc;
                if (problema == ProblemaImpressora.Nenhum)
                {
                    _reimpressoes = 0;
                    _ultimaAcao = null;
                    _desistiu = false;
                }
            }

            if (problema == ProblemaImpressora.Nenhum || agoraUtc - _desde < TempoConfirmacao)
                return new(ProblemaImpressora.Nenhum, AcaoRecuperacao.Nenhuma, problema);

            var temConserto = problema is ProblemaImpressora.FilaTravada or ProblemaImpressora.SpoolerParado;
            if (!temConserto || !recuperarSozinho || _desistiu)
                return new(problema, AcaoRecuperacao.Nenhuma, problema);

            // Dá tempo para a última tentativa fazer efeito, sem avisar ninguém ainda.
            if (_ultimaAcao is not null && agoraUtc - _ultimaAcao.Value < IntervaloEntreAcoes)
                return new(ProblemaImpressora.Nenhum, AcaoRecuperacao.Nenhuma, problema);

            if (problema == ProblemaImpressora.FilaTravada && _reimpressoes < MaxReimpressoes)
            {
                _reimpressoes++;
                _ultimaAcao = agoraUtc;
                return new(ProblemaImpressora.Nenhum, AcaoRecuperacao.Reimprimir, problema);
            }

            if (_reinicios.Count < MaxReiniciosPorHora)
            {
                _reinicios.Enqueue(agoraUtc);
                _ultimaAcao = agoraUtc;
                return new(ProblemaImpressora.Nenhum, AcaoRecuperacao.ReiniciarSpooler, problema);
            }

            _desistiu = true;
            return new(problema, AcaoRecuperacao.Nenhuma, problema);
        }
    }
}
