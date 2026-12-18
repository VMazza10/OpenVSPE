using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace OpenVSPE.Core.Networking
{
    /// <summary>
    /// Resultado de uma verificação do IP local.
    /// </summary>
    public enum EstadoIpLocal
    {
        /// <summary>O computador está sem nenhum IP de rede (cabo solto, Wi-Fi caiu). Não é tratado como mudança.</summary>
        SemRede,

        /// <summary>Ainda não havia IP conhecido; o IP atual passou a ser o conhecido.</summary>
        Registrado,

        /// <summary>O IP conhecido continua no computador.</summary>
        Igual,

        /// <summary>O IP conhecido sumiu, mas ainda não foi confirmado (evita alarme falso em oscilações rápidas).</summary>
        Suspeito,

        /// <summary>O IP conhecido sumiu e o computador está com outro IP.</summary>
        Mudou
    }

    /// <summary>
    /// Decide se o IP local do computador mudou em relação ao último IP conhecido.
    /// Só acusa mudança quando o IP conhecido não existe mais em nenhuma placa de rede
    /// por um tempo seguido (padrão: 15 segundos). Assim uma VPN ou placa virtual que aparece
    /// não dispara o alarme, e uma queda rápida de rede também não.
    /// </summary>
    public sealed class DetectorMudancaIp
    {
        private DateTime? _sumiuEm;

        public DetectorMudancaIp(string? ipConhecido, TimeSpan? tempoConfirmacao = null)
        {
            IpConhecido = string.IsNullOrWhiteSpace(ipConhecido) ? null : ipConhecido.Trim();
            TempoConfirmacao = tempoConfirmacao ?? TimeSpan.FromSeconds(15);
            if (TempoConfirmacao < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(tempoConfirmacao));
        }

        /// <summary>Último IP aceito para este computador.</summary>
        public string? IpConhecido { get; private set; }

        /// <summary>IP atual quando o estado é <see cref="EstadoIpLocal.Mudou"/>.</summary>
        public string? IpNovo { get; private set; }

        /// <summary>Por quanto tempo o IP conhecido precisa ficar sumido para confirmar a mudança.</summary>
        public TimeSpan TempoConfirmacao { get; }

        /// <param name="ipsAtuais">Todos os IPv4 ativos do computador, sem o 127.0.0.1.</param>
        /// <param name="ipPrincipal">IP da placa que tem a rota padrão, se houver.</param>
        /// <param name="agora">Hora da verificação.</param>
        public EstadoIpLocal Verificar(IReadOnlyCollection<string> ipsAtuais, string? ipPrincipal, DateTime agora)
        {
            if (ipsAtuais.Count == 0)
            {
                _sumiuEm = null;
                IpNovo = null;
                return EstadoIpLocal.SemRede;
            }

            var atual = ipPrincipal is not null && ipsAtuais.Contains(ipPrincipal)
                ? ipPrincipal
                : ipsAtuais.First();

            if (IpConhecido is null)
            {
                IpConhecido = atual;
                return EstadoIpLocal.Registrado;
            }

            if (ipsAtuais.Contains(IpConhecido))
            {
                _sumiuEm = null;
                IpNovo = null;
                return EstadoIpLocal.Igual;
            }

            _sumiuEm ??= agora;
            if (agora - _sumiuEm.Value < TempoConfirmacao)
                return EstadoIpLocal.Suspeito;

            IpNovo = atual;
            return EstadoIpLocal.Mudou;
        }

        /// <summary>Aceita o IP novo como o IP correto deste computador.</summary>
        public void Aceitar(string ip)
        {
            IpConhecido = ip;
            IpNovo = null;
            _sumiuEm = null;
        }
    }

    /// <summary>
    /// Lê os IPs locais do computador.
    /// </summary>
    public static class IpLocal
    {
        /// <summary>
        /// Diz se o texto é um IPv4 de verdade para copiar (ex.: "192.168.3.100").
        /// Recusa vazio, "-" e 0.0.0.0, que só aparecem enquanto o IP não foi lido.
        /// </summary>
        public static bool PodeCopiar(string? ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return false;
            var texto = ip.Trim();
            if (texto.Split('.').Length != 4) return false;
            return IPAddress.TryParse(texto, out var endereco)
                && endereco.AddressFamily == AddressFamily.InterNetwork
                && !endereco.Equals(IPAddress.Any);
        }

        /// <summary>
        /// IPv4 de todas as placas de rede ligadas, sem loopback e sem túneis.
        /// </summary>
        public static List<string> ListarIps()
        {
            var ips = new List<string>();
            try
            {
                foreach (var placa in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (placa.OperationalStatus != OperationalStatus.Up
                        || placa.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                        continue;

                    foreach (var endereco in placa.GetIPProperties().UnicastAddresses)
                    {
                        if (endereco.Address.AddressFamily == AddressFamily.InterNetwork
                            && !IPAddress.IsLoopback(endereco.Address))
                        {
                            ips.Add(endereco.Address.ToString());
                        }
                    }
                }
            }
            catch (NetworkInformationException) { }

            return ips.Distinct().ToList();
        }

        /// <summary>
        /// IP da placa que o Windows usa para sair para a rede (rota padrão).
        /// Não envia nenhum pacote. Retorna nulo se não houver rota.
        /// </summary>
        public static string? ObterIpPrincipal()
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect("8.8.8.8", 80);
                if (socket.LocalEndPoint is IPEndPoint ep && !ep.Address.Equals(IPAddress.Any))
                    return ep.Address.ToString();
            }
            catch (SocketException) { }

            return null;
        }
    }
}
