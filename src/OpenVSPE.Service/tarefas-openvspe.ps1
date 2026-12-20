# ===================================================================
# OpenVSPE - Cria (ou remove, com -Remover) as tarefas agendadas do OpenVSPE.
# O instalador roda este script como administrador. Pode ser rodado à mão também.
#
#  \OpenVSPE\Vigia             Abre o OpenVSPE se ele não estiver aberto: 1 minuto depois do logon
#                              e depois a cada 1 minuto. Se já estiver aberto, não faz nada.
#                              Garante que o OpenVSPE volte mesmo se a tela e o motor caírem juntos.
#  \OpenVSPE\ReiniciarSpooler  Reinicia o Spooler e limpa a fila (roda como SYSTEM).
#                              Qualquer usuário pode disparar, para o motor destravar a impressão
#                              sem precisar rodar como administrador.
#  \OpenVSPE\Atualizar         Quando o computador liga, instala a versão nova das Releases do
#                              GitHub (roda como SYSTEM). Só instala no começo do boot, para não
#                              travar o cliente no meio da operação. Veja atualizar-openvspe.ps1.
# ===================================================================
param(
    [string]$PastaInstalacao = (Split-Path -Parent $PSScriptRoot),
    [switch]$Remover
)

$ErrorActionPreference = 'Stop'
$servico = New-Object -ComObject Schedule.Service
$servico.Connect()
$raiz = $servico.GetFolder('\')

if ($Remover) {
    try {
        $pasta = $servico.GetFolder('\OpenVSPE')
        foreach ($nome in 'Vigia', 'ReiniciarSpooler', 'Atualizar') { try { $pasta.DeleteTask($nome, 0) } catch { } }
        $raiz.DeleteFolder('OpenVSPE', 0)
    } catch { }
    Write-Host 'Tarefas do OpenVSPE removidas.'
    return
}

try { $pasta = $servico.GetFolder('\OpenVSPE') } catch { $pasta = $raiz.CreateFolder('OpenVSPE') }

function Esc([string]$texto) { [System.Security.SecurityElement]::Escape($texto) }

# ---------- Vigia: reabre a tela (que reabre o motor) ----------
$pastaUi = Join-Path $PastaInstalacao 'ui'
$exe = Get-ChildItem -Path $pastaUi -Filter 'OpenVSPE*.exe' -File |
    Sort-Object @{ Expression = { $_.Name -like '*_v*' }; Descending = $true }, @{ Expression = 'Name'; Descending = $true } |
    Select-Object -First 1
if (-not $exe) { throw "Executável do OpenVSPE não encontrado em $pastaUi" }

$xmlVigia = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Abre o OpenVSPE se ele não estiver aberto (não faz nada se já estiver).</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <Delay>PT1M</Delay>
      <Repetition>
        <Interval>PT1M</Interval>
        <StopAtDurationEnd>false</StopAtDurationEnd>
      </Repetition>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <GroupId>S-1-5-32-545</GroupId>
      <RunLevel>LeastPrivilege</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>false</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>4</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>$(Esc $exe.FullName)</Command>
      <Arguments>--vigia-agendado</Arguments>
      <WorkingDirectory>$(Esc $pastaUi)</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@

# 6 = criar ou atualizar; 4 = grupo (roda na sessão de quem estiver logado)
$pasta.RegisterTask('Vigia', $xmlVigia, 6, $null, $null, 4, $null) | Out-Null
Write-Host "Tarefa \OpenVSPE\Vigia criada ($($exe.Name))."

# ---------- ReiniciarSpooler: roda como SYSTEM, qualquer usuário pode disparar ----------
$script = Join-Path $PastaInstalacao 'service\reiniciar-spooler.ps1'
$xmlSpooler = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Reinicia o Spooler e limpa a fila de impressão. Disparada pelo OpenVSPE quando a fila trava.</Description>
  </RegistrationInfo>
  <Triggers />
  <Principals>
    <Principal id="Author">
      <UserId>S-1-5-18</UserId>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <ExecutionTimeLimit>PT5M</ExecutionTimeLimit>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>powershell.exe</Command>
      <Arguments>-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "$(Esc $script)"</Arguments>
    </Exec>
  </Actions>
</Task>
"@

# SYSTEM e administradores: controle total. Usuários autenticados: ler e executar (disparar).
$sddl = 'D:(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;AU)'
# 5 = conta de serviço (SYSTEM)
$pasta.RegisterTask('ReiniciarSpooler', $xmlSpooler, 6, 'SYSTEM', $null, 5, $sddl) | Out-Null
Write-Host 'Tarefa \OpenVSPE\ReiniciarSpooler criada.'

# ---------- Atualizar: quando o computador liga, instala a versão nova do GitHub (SYSTEM) ----------
$scriptAtualizar = Join-Path $PastaInstalacao 'service\atualizar-openvspe.ps1'
$xmlAtualizar = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Quando o computador liga, instala a versão nova do OpenVSPE publicada no GitHub. Só instala no começo do boot.</Description>
  </RegistrationInfo>
  <Triggers>
    <BootTrigger>
      <Enabled>true</Enabled>
      <Delay>PT30S</Delay>
    </BootTrigger>
    <!-- Com a Inicialização rápida do Windows, desligar e ligar não é um boot de verdade: vale o logon. -->
    <LogonTrigger>
      <Enabled>true</Enabled>
      <Delay>PT30S</Delay>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>S-1-5-18</UserId>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>false</StartWhenAvailable>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <ExecutionTimeLimit>PT2H</ExecutionTimeLimit>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>powershell.exe</Command>
      <Arguments>-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "$(Esc $scriptAtualizar)"</Arguments>
    </Exec>
  </Actions>
</Task>
"@

$pasta.RegisterTask('Atualizar', $xmlAtualizar, 6, 'SYSTEM', $null, 5, $sddl) | Out-Null
Write-Host 'Tarefa \OpenVSPE\Atualizar criada.'
