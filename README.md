# Valorant Resolution Switcher

Aplicativo desktop para Windows, desenvolvido em WPF (.NET 8). Ele monitora o
processo `VALORANT-Win64-Shipping.exe` e aplica a resolução escolhida ao monitor
selecionado. A resolução original é restaurada ao parar o monitoramento ou sair
do aplicativo. Se o aplicativo for encerrado inesperadamente, a resolução
original pendente será recuperada na próxima abertura.

## Funcionalidades

- **Dashboard:** escolha um preset ou informe uma resolução personalizada, inicie
  ou pare o monitoramento e acompanhe o estado do Valorant em tempo real. Quando
  o jogo fecha, a resolução original é restaurada e o monitoramento continua
  aguardando a próxima partida. Ao parar o monitoramento ou sair do aplicativo,
  a resolução original também é restaurada.
- **Monitores:** selecione a tela usada pelo aplicativo e atualize a lista de
  monitores conectados. Esta página é separada do Dashboard.
- **Perfis de resolução:** salve resoluções personalizadas; as seis mais recentes
  ficam disponíveis no seletor junto dos presets.
- **Miras:** salve vários códigos com nome e imagem de referência, carregue,
  copie ou exclua cada perfil individualmente. Para adicionar uma imagem, copie-a
  e cole com **Ctrl+V** na prévia ou use **Colar imagem**; **Remover imagem**
  limpa a prévia. O código e a imagem ficam salvos junto ao perfil. Após salvar
  uma mira nova, o formulário fica pronto para adicionar outra.
- **Configurações e bandeja:** inicie com o Windows, escolha se a inicialização
  automática abre minimizada e use o menu da bandeja para abrir ou controlar o
  monitoramento. Ao fechar, escolha manter o app na bandeja ou sair.
- **Dispositivos:** consulte dispositivos da categoria Monitores e, se
  necessário, solicite desativação ou reativação manual. Essas ações exigem
  privilégios de administrador e podem interromper a imagem.
- **Sobre:** veja os créditos do desenvolvedor e o card de apoio ao projeto.
  **Copiar PIX** copia a chave exibida no aplicativo e mostra uma confirmação.

## Executar

1. Abra `ResolucaoValorant.sln` no Visual Studio 2022 com a carga de trabalho
   **Desenvolvimento para desktop com .NET**; ou execute na pasta do projeto:

   ```powershell
   dotnet run --project .\ResolucaoValorant.csproj
   ```

2. Na aba **Monitores**, selecione a tela desejada. Use **Atualizar monitores**
   se ela não aparecer.
3. No **Dashboard**, selecione um preset ou escolha **Personalizada** e informe
   largura e altura.
4. Clique em **Iniciar monitoramento**. As opções atuais são salvas
   automaticamente; ao detectar o processo do Valorant, o aplicativo aplica a
   resolução selecionada.
5. Para guardar uma resolução personalizada, use **Salvar resolução como
   perfil**. Para guardar códigos de mira, use a aba **Miras**.

Na aba **Miras**, use **Carregar** para editar um perfil existente, **Copiar**
para copiar seu código e **Excluir** para remover somente aquela mira após a
confirmação. Para a imagem de referência, copie uma imagem da web ou do computador
e cole com **Ctrl+V**; a área de prévia também tem os botões **Colar imagem** e
**Remover imagem**.

Na aba **Configurações**, habilite **Iniciar com o Windows** e salve para iniciar
automaticamente ao entrar no Windows. A opção **Iniciar minimizado na bandeja**
afeta somente a inicialização do Windows; ao abrir o aplicativo manualmente, a
janela será exibida. Ao minimizar, o aplicativo fica na bandeja. Ao fechar pelo
botão **X**, escolha **Manter na bandeja** ou **Sair**. O menu do ícone da
bandeja também permite abrir, iniciar/parar o monitoramento e sair. As
configurações ficam em
`%LOCALAPPDATA%\ResolucaoValorant\settings.json`.

O monitor selecionado precisa aceitar a resolução solicitada. A alteração é
temporária e não muda a resolução persistente do Windows. Enquanto uma partida
estiver em execução, a resolução escolhida fica aplicada; ao fechar o Valorant,
a resolução original é restaurada. O monitoramento continua ativo e reaplica a
resolução escolhida quando o Valorant for iniciado novamente. A resolução
original também é restaurada ao parar o monitoramento ou sair do aplicativo.

Se o aplicativo for encerrado inesperadamente enquanto a resolução estiver
alterada, abra-o novamente para recuperar a resolução original antes de iniciar
outro monitoramento.

## Configurar resolução ultrawide no Valorant

O Valorant pode não oferecer a resolução ultrawide nativa do monitor na lista.
Para usar uma resolução personalizada:

1. No Windows, aplique ao monitor uma resolução nativa suportada de **1920 × 1080
   ou superior**. Não use uma resolução que o monitor não aceite.
2. No aplicativo, selecione o monitor e a resolução desejada e salve as
   configurações.
3. Se necessário, abra **Dispositivos** e use **Desativar dispositivos encontrados**.
   Essa operação desativa todos os dispositivos presentes na categoria
   **Monitores**; consulte o alerta e as instruções de recuperação abaixo antes
   de continuar.
4. No Valorant, abra **Configurações > Vídeo > Geral** e defina:
   - **Exibir modo:** Janela em tela cheia.
   - **Resolução:** Personalizado.
   - **Monitor:** selecione o monitor desejado.
   - **Método de proporção de tela:** escolha **Preencher** ou **Letterbox**,
     conforme prefira preencher a tela ou manter a proporção da imagem.
5. Clique em **Aplicar** e mantenha essas opções. Inicie o monitoramento no
   aplicativo antes de abrir o jogo.

As opções disponíveis podem variar conforme o monitor e a versão do jogo.
Desativar dispositivos pode apagar a imagem; não faça isso sem uma forma segura
de reativá-los.

## Dispositivos de monitor

A aba **Dispositivos** permite solicitar ao Windows a desativação dos dispositivos
presentes na categoria **Monitores**. Essa ação requer confirmação e aprovação do UAC
(privilégios de administrador). Desativar todos os dispositivos presentes nessa
categoria pode deixar a tela sem imagem; o aplicativo não os reativa automaticamente. Use **Reativar
dispositivos registrados** nessa aba para reativar os dispositivos desativados
por ele. Os identificadores são guardados em
`%LOCALAPPDATA%\ResolucaoValorant\disabled-monitor-devices.json`.

Se a tela ficar sem imagem e não for possível abrir o aplicativo, execute o
comando abaixo em uma janela do PowerShell como administrador para tentar
reativar os dispositivos registrados:

```powershell
Get-Content "$env:LOCALAPPDATA\ResolucaoValorant\disabled-monitor-devices.json" |
  ConvertFrom-Json |
  ForEach-Object { pnputil.exe /enable-device $_.InstanceId }
```

Depois de confirmar que todos foram reativados, remova o arquivo de estado para
limpar a lista pendente:

```powershell
Remove-Item "$env:LOCALAPPDATA\ResolucaoValorant\disabled-monitor-devices.json"
```
