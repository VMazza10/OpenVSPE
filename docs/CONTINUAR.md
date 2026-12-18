# Como continuar o OpenVSPE

Atualizado em 17/12/2026.

## Antes de tudo

- Rode `git pull` no `main`. Em 17/12 o `main` local estava 19 commits atrás do GitHub (parado na 2.0.12 enquanto o GitHub já tinha a 2.0.17).
- Compilar e testar: `dotnet build OpenVSPE.sln -c Release` e `dotnet test tests/OpenVSPE.Tests -c Release`.
- Release: `scripts/build.ps1` sobe a versão sozinho e gera o instalador e o `.zip`.

## Estado

Feito (no `main`, ainda sem release):

1. **Instalador remove o VSP antigo.** Ao clicar em Instalar/Atualizar, o instalador procura o VspeXMenu (`Program Files\VspeXMenu`, serviço e regra de firewall `VspeXMenu`), o Virtual Serial Ports Emulator da Eterlogic (chave Uninstall) e atalhos ou entradas `Run` que apontem para `VspeXMenu`, `VSPEmulator` ou `.vspe`. Se achar algo, pergunta; só remove se a resposta for Sim. Código: `VspAntigo` e `EhVspAntigo` em `src/OpenVSPE.Setup/MainWindow.xaml.cs`.
2. **Testar balança.** O botão "Testar" num canal Serial conecta na porta TCP do canal, manda ENQ (0x05) e mostra o que a balança respondeu. Código: `src/OpenVSPE.Core/TesteBalanca.cs`, testes em `tests/OpenVSPE.Tests/TesteBalancaTests.cs`.

Verificado: build Release limpo, 94 testes passando, detecção do VSP antigo rodada em 32 bits nesta máquina (achou `C:\Program Files (x86)\VspeXMenu`).

## Próximo passo

1. Gerar a release (2.0.18) com `scripts/build.ps1` e publicar no GitHub.
2. Testar num cliente: instalar por cima de um PC com o VSP antigo e conferir que ele sumiu da inicialização. Com peso na balança, clicar em "Testar".

## Pendências e riscos

- A desinstalação da Eterlogic não foi testada de verdade (não há VSPE da Eterlogic nesta máquina). Se o desinstalador for MSI, roda `/X ... /qb /norestart`; senão roda o `UninstallString` como está, e a janela dele pode aparecer.
- O teste da balança manda ENQ também para o sistema de vendas conectado no mesmo canal, que recebe um peso a mais. É inofensivo para quem lê o peso por pedido.
- O peso aparece cru, do jeito que a balança mandou. Não há conversão por protocolo.

## Decisões (não reabrir)

- "VSP antigo" é o Virtual Serial Ports Emulator da Eterlogic (o do "Connector", ícone de conector serial com fundo verde), confirmado pelo usuário com print em 17/12. A entrada de desinstalação é achada pelo nome "Serial Ports Emulator" ou pelo fabricante "Eterlogic". O VspeXMenu entra junto porque também é antigo e disputa as portas.
- O VSP antigo só é removido depois de perguntar. Os canais do VspeXMenu em `ProgramData\VspeXMenu` nunca são apagados.
- O teste da balança passa pela porta TCP, não pela COM: quem segura a COM é o motor.
- O mesmo botão "Testar" serve para impressora e balança, conforme o tipo do canal.

## Cuidados do ambiente

- O instalador é x86: `ProgramFiles` aponta para `C:\Program Files (x86)`.
- Esta máquina não tem o runtime .NET x86. Para rodar um teste de 32 bits, use `dotnet run -r win-x86 --self-contained`.
- Commits sem coautoria de IA.
