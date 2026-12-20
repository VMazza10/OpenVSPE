using System.Globalization;
using System.Text;
using OpenVSPE.Core.Models;

namespace OpenVSPE.Core.Configuration
{
    /// <summary>
    /// Lê os canais do arquivo .vspe do VSPE antigo (Virtual Serial Ports Emulator da Eterlogic).
    /// </summary>
    /// <remarks>
    /// Formato visto num .vspe real (binário, inteiros de 4 bytes little-endian):
    /// quantidade de dispositivos; para cada um, o tipo e os parâmetros, cada texto precedido do seu tamanho.
    /// Parâmetros do TcpServer: "5555;3;19200,0,8,1,0,-1;1;;0;0" = porta TCP; número da COM;
    /// velocidade, paridade (0 nenhuma, 1 ímpar, 2 par, 3 marca, 4 espaço), bits de dados, bits de parada, fluxo.
    /// Os outros campos não têm uso no OpenVSPE.
    /// </remarks>
    public static class ArquivoVspe
    {
        /// <summary>Extensão do arquivo do VSPE antigo.</summary>
        public const string Extensao = ".vspe";

        /// <summary>Porta que o NetPrint usa para balança.</summary>
        private const int PortaBalancaNetPrint = 8899;

        /// <summary>
        /// Lê os canais TcpServer do arquivo. Outros tipos de dispositivo do VSPE ficam de fora.
        /// </summary>
        public static List<ChannelConfig> LerCanais(byte[] dados) => Ler(dados).Canais;

        /// <summary>
        /// Lê os canais TcpServer e devolve também quantos dispositivos de outro tipo ficaram de fora.
        /// </summary>
        public static (List<ChannelConfig> Canais, int Ignorados) Ler(byte[] dados)
        {
            var canais = new List<ChannelConfig>();
            int ignorados = 0;
            int posicao = 0;

            int quantidade = LerInteiro(dados, ref posicao);
            if (quantidade < 0 || quantidade > 1000)
                throw new InvalidDataException("O arquivo não é um .vspe válido.");

            for (int i = 0; i < quantidade; i++)
            {
                string tipo = LerTexto(dados, ref posicao);
                string parametros = LerTexto(dados, ref posicao);

                if (!tipo.Equals("TcpServer", StringComparison.OrdinalIgnoreCase))
                {
                    ignorados++;
                    continue;
                }

                canais.Add(CanalTcpServer(parametros));
            }

            return (canais, ignorados);
        }

        private static ChannelConfig CanalTcpServer(string parametros)
        {
            var campos = parametros.Split(';');
            if (campos.Length < 3
                || !int.TryParse(campos[0], NumberStyles.None, CultureInfo.InvariantCulture, out int portaTcp) || portaTcp is < 1 or > 65535
                || !int.TryParse(campos[1], NumberStyles.None, CultureInfo.InvariantCulture, out int numeroCom) || numeroCom < 1)
                throw new InvalidDataException("O arquivo .vspe tem um canal inválido.");

            var serial = campos[2].Split(',');
            int Numero(int indice, int padrao) =>
                indice < serial.Length && int.TryParse(serial[indice], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int valor) ? valor : padrao;

            int baud = Numero(0, 9600);
            int paridade = Numero(1, 0);
            int bitsDados = Numero(2, 8);
            int bitsParada = Numero(3, 1);

            string portaCom = $"COM{numeroCom}";
            return new ChannelConfig
            {
                // Id fixo: importar o mesmo arquivo de novo dá os mesmos canais.
                Id = $"vspe-{portaTcp}-{numeroCom}",
                Nome = portaCom,
                Tipo = ChannelType.Serial,
                PortaTcp = portaTcp,
                PortaCom = portaCom,
                BaudRate = baud > 0 ? baud : 9600,
                Paridade = paridade is >= 0 and <= 4 ? (Parity)paridade : Parity.None,
                DataBits = bitsDados is >= 5 and <= 8 ? bitsDados : 8,
                StopBits = bitsParada == 2 ? StopBits.Two : StopBits.One,
                ControleFluxo = Handshake.None,
                IsBalanca = portaTcp == PortaBalancaNetPrint
            };
        }

        private static int LerInteiro(byte[] dados, ref int posicao)
        {
            if (posicao + 4 > dados.Length)
                throw new InvalidDataException("O arquivo não é um .vspe válido.");
            int valor = BitConverter.ToInt32(dados, posicao);
            posicao += 4;
            return valor;
        }

        private static string LerTexto(byte[] dados, ref int posicao)
        {
            int tamanho = LerInteiro(dados, ref posicao);
            if (tamanho < 0 || posicao + tamanho > dados.Length)
                throw new InvalidDataException("O arquivo não é um .vspe válido.");
            string texto = Encoding.Latin1.GetString(dados, posicao, tamanho);
            posicao += tamanho;
            return texto;
        }
    }
}
