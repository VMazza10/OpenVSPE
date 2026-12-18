using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenVSPE.Core
{
    /// <summary>
    /// Lê o peso da balança pela porta TCP do canal, a mesma que o sistema de vendas usa: o motor segura a porta COM.
    /// </summary>
    public static class TesteBalanca
    {
        /// <summary>
        /// Devolve o que a balança mandou, sem caracteres de controle. Lista vazia: a balança não respondeu.
        /// Falha ao conectar (canal parado) sobe como exceção.
        /// </summary>
        public static async Task<List<string>> LerAsync(string ipEscuta, int porta, int esperaMs = 3000)
        {
            string ip = string.IsNullOrWhiteSpace(ipEscuta) || ipEscuta == "0.0.0.0" ? "127.0.0.1" : ipEscuta;
            using var tcp = new TcpClient();
            using var tempo = new CancellationTokenSource(esperaMs);
            await tcp.ConnectAsync(ip, porta, tempo.Token);
            var stream = tcp.GetStream();

            // ENQ pede o peso nas balanças Toledo, Filizola e Urano; as que mandam o peso sem parar ignoram.
            await stream.WriteAsync(new byte[] { 0x05 }, tempo.Token);

            var recebido = new StringBuilder();
            var buffer = new byte[256];
            try
            {
                int n;
                while ((n = await stream.ReadAsync(buffer, tempo.Token)) > 0)
                {
                    if (recebido.Length == 0) tempo.CancelAfter(500); // o resto da leitura chega logo depois do primeiro pedaço
                    recebido.Append(Encoding.ASCII.GetString(buffer, 0, n));
                }
            }
            catch (OperationCanceledException) { }

            return Regex.Split(recebido.ToString(), @"[^\x20-\x7E]+")
                .Select(l => l.Trim()).Where(l => l.Length > 0).Distinct().TakeLast(3).ToList();
        }

        /// <summary>
        /// Traduz os códigos que a balança manda no lugar do peso (Toledo, Filizola e Urano):
        /// NNNN = sem peso/negativo, IIII = peso instável, SSSS = acima do limite. Peso normal devolve null.
        /// </summary>
        public static (string Mensagem, string Dica)? Interpretar(IEnumerable<string> leitura)
        {
            foreach (var l in leitura.Reverse())
            {
                if (Regex.IsMatch(l, @"^N{3,}$")) return ("Balança sem peso.", "Coloque um produto no prato e clique em Testar de novo.");
                if (Regex.IsMatch(l, @"^I{3,}$")) return ("Peso instável.", "Espere o peso parar no prato e clique em Testar de novo.");
                if (Regex.IsMatch(l, @"^S{3,}$")) return ("Peso acima do limite da balança.", "Tire o excesso do prato e clique em Testar de novo.");
            }
            return null;
        }
    }
}
