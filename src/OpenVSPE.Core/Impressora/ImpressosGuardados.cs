namespace OpenVSPE.Core.Impressora
{
    /// <summary>
    /// Guarda por alguns minutos uma cópia de cada impresso mandado para a fila,
    /// para reenviar se o Spooler precisar ser reiniciado (o que apaga a fila).
    /// Cada impresso é reenviado no máximo uma vez, para não imprimir em dobro sem fim.
    /// </summary>
    public sealed class ImpressosGuardados
    {
        private sealed record Item(byte[] Dados, DateTime GuardadoUtc, bool JaReenviado);

        private readonly Dictionary<int, Item> _itens = new();
        private readonly object _lock = new();

        public TimeSpan TempoGuardado { get; init; } = TimeSpan.FromMinutes(10);
        public int MaxItens { get; init; } = 50;

        public int Quantidade
        {
            get { lock (_lock) return _itens.Count; }
        }

        public void Guardar(int idTrabalho, byte[] dados, DateTime agoraUtc, bool jaReenviado = false)
        {
            lock (_lock)
            {
                Limpar(agoraUtc);
                _itens[idTrabalho] = new Item(dados, agoraUtc, jaReenviado);
                while (_itens.Count > MaxItens)
                    _itens.Remove(_itens.MinBy(i => i.Value.GuardadoUtc).Key);
            }
        }

        /// <summary>
        /// Tira da lista os impressos destes trabalhos e devolve, em ordem de envio,
        /// os que ainda podem ser reenviados.
        /// </summary>
        public List<byte[]> RetirarParaReenviar(IEnumerable<int> idsTrabalhos, DateTime agoraUtc)
        {
            lock (_lock)
            {
                Limpar(agoraUtc);
                var retirados = new List<Item>();
                foreach (var id in idsTrabalhos.Distinct())
                {
                    if (_itens.Remove(id, out var item))
                        retirados.Add(item);
                }

                return retirados
                    .Where(i => !i.JaReenviado)
                    .OrderBy(i => i.GuardadoUtc)
                    .Select(i => i.Dados)
                    .ToList();
            }
        }

        private void Limpar(DateTime agoraUtc)
        {
            foreach (var id in _itens.Where(i => agoraUtc - i.Value.GuardadoUtc > TempoGuardado).Select(i => i.Key).ToList())
                _itens.Remove(id);
        }
    }
}
