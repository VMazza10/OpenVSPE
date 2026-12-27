# ===================================================================
# OpenVSPE - Cria (ou remove, com -Remover) as tarefas agendadas do OpenVSPE.
# O instalador roda este script como administrador. Pode ser rodado à mão também.
#
#  \OpenVSPE\Iniciar           Abre o OpenVSPE no logon de qualquer usuário do computador
#                              (opção "Abrir junto com o Windows" em Configurações).
#  \OpenVSPE\Vigia             Abre o OpenVSPE se ele não estiver aberto: 1 minuto depois do logon
#                              e depois a cada 1 minuto. Se já estiver aberto, não faz nada.
#                              Garante que o OpenVSPE volte mesmo se a tela e o motor caírem juntos.
#  \OpenVSPE\ReiniciarSpooler  Reinicia o Spooler e limpa a fila (roda como SYSTEM).
#                              Qualquer usuário pode disparar, para o motor destravar a impressão
#                              sem precisar rodar como administrador.
#  (\OpenVSPE\Atualizar, da 2.0.33, é apagada: a atualização voltou a ser à mão.)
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
        foreach ($nome in 'Iniciar', 'Vigia', 'ReiniciarSpooler', 'Atualizar') { try { $pasta.DeleteTask($nome, 0) } catch { } }
        $raiz.DeleteFolder('OpenVSPE', 0)
    } catch { }
    Write-Host 'Tarefas do OpenVSPE removidas.'
    return
}

try { $pasta = $servico.GetFolder('\OpenVSPE') } catch { $pasta = $raiz.CreateFolder('OpenVSPE') }

function Esc([string]$texto) { [System.Security.SecurityElement]::Escape($texto) }

# ---------- Executável da tela (que abre o motor) ----------
$pastaUi = Join-Path $PastaInstalacao 'ui'
$exe = Get-ChildItem -Path $pastaUi -Filter 'OpenVSPE*.exe' -File |
    Sort-Object @{ Expression = { $_.Name -like '*_v*' }; Descending = $true }, @{ Expression = 'Name'; Descending = $true } |
    Select-Object -First 1
if (-not $exe) { throw "Executável do OpenVSPE não encontrado em $pastaUi" }

# ---------- Iniciar: abre no logon, em qualquer usuário ----------
# "Parallel": a cópia de um usuário que continua logado não impede o logon de outro.
# O próprio programa sai se já estiver aberto nesta sessão ou em outro usuário.
$xmlIniciar = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Abre o OpenVSPE quando qualquer usuário entra no Windows.</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <Delay>PT5S</Delay>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <GroupId>S-1-5-32-545</GroupId>
      <RunLevel>LeastPrivilege</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>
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
      <Arguments>--inicio-windows</Arguments>
      <WorkingDirectory>$(Esc $pastaUi)</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@

# 6 = criar ou atualizar; 4 = grupo (roda na sessão de quem estiver logado)
$pasta.RegisterTask('Iniciar', $xmlIniciar, 6, $null, $null, 4, $null) | Out-Null
Write-Host "Tarefa \OpenVSPE\Iniciar criada ($($exe.Name))."

# ---------- Vigia: reabre a tela (que reabre o motor) ----------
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

# ---------- Atualizar: a atualização automática da 2.0.33 saiu (a atualização volta a ser à mão) ----------
# Apaga a tarefa se ela existir. Quando a própria tarefa da 2.0.33 está instalando esta versão,
# a instância que está rodando continua até o fim; só não roda de novo.
try {
    $pasta.DeleteTask('Atualizar', 0)
    Write-Host 'Tarefa \OpenVSPE\Atualizar removida (atualização volta a ser à mão).'
} catch { }
