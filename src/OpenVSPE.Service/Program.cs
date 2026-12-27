using OpenVSPE.Core;
using OpenVSPE.Core.Configuration;
using OpenVSPE.Core.Logging;
using OpenVSPE.Service;

// ===== OpenVSPE Windows Service =====
// Este é o ponto de entrada do serviço Windows.
// Pode rodar como serviço (via SCM) ou como console (para debug).

// Um segundo motor encerra sem exibir aviso.
// No "Reiniciar motor" (--reinicio), espera o antigo terminar de fechar antes de desistir.
bool reinicio = args.Contains(Vigia.ArgumentoReinicioMotor);
using var mutexMotor = Vigia.PegarVaga(Vigia.MutexMotor, out bool motorNovo);
if (mutexMotor is null)
    return;
if (!motorNovo
    && !(reinicio && Vigia.EsperarVagaMotor(mutexMotor, TimeSpan.FromSeconds(Vigia.EsperaReinicioMotorSegundos))))
{
    return;
}

// Já roda em outro usuário do Windows: não disputa as portas com ele.
if (Vigia.MotorEmOutroUsuario())
    return;

var builder = Host.CreateApplicationBuilder(args.Where(arg => arg != Vigia.ArgumentoReinicioMotor).ToArray());

// Configura como Windows Service
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "OpenVSPE";
});

// Registra dependências
builder.Services.AddSingleton<LogManager>();
builder.Services.AddSingleton<ConfigManager>();
builder.Services.AddHostedService<ChannelManagerService>();
builder.Services.AddHostedService<VigiaTelaService>();

var host = builder.Build();
host.Run();
