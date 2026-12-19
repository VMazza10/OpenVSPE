namespace OpenVSPE.Core.Impressora
{
    /// <summary>Um passo do vigia da impressora (ex.: "Mandei imprimir de novo"), para aparecer no log da tela.</summary>
    public sealed class EventoImpressora
    {
        public long Seq { get; set; }
        public DateTime Hora { get; set; }
        public string Texto { get; set; } = string.Empty;
    }

    /// <summary>
    /// Guarda os últimos passos do vigia no motor. A tela lê pelo status e mostra só os que ainda não viu.
    /// </summary>
    public sealed class HistoricoEventosImpressora
    {
        private readonly object _lock = new();
        private readonly Queue<EventoImpressora> _eventos = new();
        private long _seq;

        public int Maximo { get; init; } = 20;

        public void Registrar(string texto, DateTime? hora = null)
        {
            lock (_lock)
            {
                _eventos.Enqueue(new EventoImpressora { Seq = ++_seq, Hora = hora ?? DateTime.Now, Texto = texto });
                while (_eventos.Count > Maximo)
                    _eventos.Dequeue();
            }
        }

        public List<EventoImpressora> Listar()
        {
            lock (_lock) return _eventos.ToList();
        }
    }

    /// <summary>
    /// Lado da tela: lembra o último passo mostrado de cada canal e devolve só os novos.
    /// Na primeira leitura de um canal não repete o histórico antigo (só os últimos 2 minutos).
    /// Se o motor reiniciar (números voltam a começar do 1), passa a mostrar de novo.
    /// </summary>
    public sealed class LeitorEventosImpressora
    {
        private readonly Dictionary<string, long> _ultimo = new();

        public TimeSpan JanelaInicial { get; init; } = TimeSpan.FromMinutes(2);

        public List<EventoImpressora> Novos(string canal, IReadOnlyList<EventoImpressora>? eventos, DateTime agora)
        {
            var lista = eventos ?? Array.Empty<EventoImpressora>();
            var maior = lista.Count == 0 ? 0 : lista.Max(e => e.Seq);

            if (!_ultimo.TryGetValue(canal, out var ultimo))
            {
                _ultimo[canal] = maior;
                return lista.Where(e => agora - e.Hora <= JanelaInicial).OrderBy(e => e.Seq).ToList();
            }

            if (maior < ultimo)
                ultimo = 0; // motor reiniciado

            _ultimo[canal] = Math.Max(maior, ultimo);
            return lista.Where(e => e.Seq > ultimo).OrderBy(e => e.Seq).ToList();
        }
    }
}
