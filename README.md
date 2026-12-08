Valorant Resolution Switcher
Aplicativo desktop para Windows, desenvolvido em WPF (.NET 8).

O Valorant Resolution Switcher monitora o processo VALORANT-Win64-Shipping.exe e aplica automaticamente a resolução escolhida ao monitor selecionado. A resolução original é restaurada ao parar o monitoramento, fechar o jogo ou encerrar o aplicativo.

Ideal para jogadores que utilizam monitores ultrawide ou resoluções esticadas e desejam evitar alterações manuais a cada partida.

Download
Caso prefira testar o aplicativo sem compilar o código-fonte, uma versão executável está disponível no link abaixo:

🔗 https://drive.google.com/file/d/16jGsEj6zVDKCnLmYnKkREHIJldgRO6Sm/view?usp=sharing

Funcionalidades

🎮 Dashboard

Escolha um preset de resolução ou informe uma resolução personalizada.
Inicie ou pare o monitoramento.
Acompanhe o estado do Valorant em tempo real.
Quando o jogo fecha, a resolução original é restaurada automaticamente.
O monitoramento continua aguardando a próxima partida.
Ao parar o monitoramento ou sair do aplicativo, a resolução original também é restaurada.

🖥️ Monitores

Selecione o monitor utilizado pelo aplicativo.
Atualize a lista de monitores conectados.
Página dedicada e separada do Dashboard.

📐 Perfis de Resolução

Salve resoluções personalizadas.
As seis resoluções mais recentes ficam disponíveis no seletor junto aos presets.

🎯 Miras

Salve múltiplos perfis de mira.
Associe nome, código e imagem de referência.
Carregue, copie ou exclua perfis individualmente.
Cole imagens diretamente utilizando Ctrl + V.
Utilize os botões Colar imagem e Remover imagem.
Após salvar uma mira, o formulário fica pronto para cadastrar outra.

⚙️ Configurações e Bandeja

Inicialização automática com o Windows.
Opção para iniciar minimizado.
Menu completo na bandeja do sistema.
Possibilidade de abrir, iniciar/parar monitoramento e sair.
Ao fechar pelo botão X, escolha entre:
Manter na bandeja.
Encerrar completamente o aplicativo.

🛠️ Dispositivos

Consulta dispositivos da categoria Monitores.
Permite solicitar desativação ou reativação manual.
Requer privilégios de administrador.
Pode interromper temporariamente a imagem do monitor.

❤️ Sobre

Informações do desenvolvedor.
Informações da versão.
Área de apoio ao projeto.
Botão para copiar automaticamente a chave PIX.
Aviso
Este aplicativo:

✅ Não modifica arquivos do jogo.

✅ Não injeta DLLs.

✅ Não lê memória do Valorant.

✅ Não altera o funcionamento do jogo.

✅ Apenas monitora a existência do processo do Valorant e altera configurações de exibição do Windows.

Como Executar
Visual Studio
Abra o arquivo:

ResolucaoValorant.sln
Utilizando o Visual Studio 2022 com a carga de trabalho:

Desenvolvimento para desktop com .NET
Terminal
dotnet run --project .\ResolucaoValorant.csproj
Utilização
1. Selecionar Monitor
Na aba Monitores:

Escolha a tela desejada.
Utilize Atualizar monitores caso ela não apareça.
2. Definir Resolução
No Dashboard:

Escolha um preset.
Ou selecione Personalizada.
Informe largura e altura.
3. Iniciar Monitoramento
Clique em:

Iniciar monitoramento
Ao detectar o processo do Valorant:

A resolução configurada será aplicada.
Ao fechar o jogo, a resolução original será restaurada.
4. Salvar Perfis
Use Salvar resolução como perfil para guardar resoluções.
Use a aba Miras para gerenciar códigos de mira.
Gerenciamento de Miras
Na aba Miras você pode:

Carregar uma mira existente.
Copiar o código da mira.
Excluir uma mira.
Adicionar uma imagem de referência.
Para inserir uma imagem:

Ctrl + V
ou utilize:

Colar imagem
Para remover:

Remover imagem
Inicialização com o Windows
Na aba Configurações:

Ative Iniciar com o Windows.
Salve as configurações.
Também é possível:

Iniciar minimizado na bandeja
Ao abrir o aplicativo manualmente, a janela será exibida normalmente.

As configurações ficam armazenadas em:

%LOCALAPPDATA%\ResolucaoValorant\settings.json
Recuperação de Resolução
O monitor selecionado precisa aceitar a resolução configurada.

A alteração é temporária e não modifica permanentemente a resolução do Windows.

Se o aplicativo for encerrado inesperadamente enquanto a resolução estiver alterada:

Abra novamente o aplicativo.
A resolução original será recuperada.
Inicie um novo monitoramento apenas após a restauração.
Configuração para Monitores Ultrawide
O Valorant pode não disponibilizar a resolução ultrawide desejada automaticamente.

Passo 1
Configure o Windows para uma resolução nativa suportada:

1920 x 1080 ou superior
Passo 2
No aplicativo:

Escolha o monitor.
Selecione a resolução desejada.
Salve as configurações.
Passo 3
Se necessário:

Dispositivos → Desativar dispositivos encontrados
⚠️ Leia os avisos antes de utilizar esta funcionalidade.

Passo 4
No Valorant:

Configurações > Vídeo > Geral
Configure:

Modo de Exibição:
Janela em Tela Cheia
Resolução:
Personalizado
Monitor:
Monitor desejado
Método de Proporção:
Preencher ou Letterbox
Passo 5
Clique em:

Aplicar
Inicie o monitoramento antes de abrir o jogo.

Dispositivos de Monitor
A aba Dispositivos permite solicitar ao Windows:

Desativar dispositivos.
Reativar dispositivos.
As ações exigem:

Permissão de Administrador (UAC)
Os dispositivos desativados são armazenados em:

%LOCALAPPDATA%\ResolucaoValorant\disabled-monitor-devices.json
Caso a tela fique sem imagem, execute o PowerShell como administrador:

Get-Content "$env:LOCALAPPDATA\ResolucaoValorant\disabled-monitor-devices.json" |
  ConvertFrom-Json |
  ForEach-Object { pnputil.exe /enable-device $_.InstanceId }
Após restaurar:

Remove-Item "$env:LOCALAPPDATA\ResolucaoValorant\disabled-monitor-devices.json"

❤️ Apoie o Projeto

Gostou do Valorant Resolution Switcher?

As doações ajudam a manter o projeto ativo e a implementar novas funcionalidades.

PIX
salatielcrist@gmail.com
Obrigado por apoiar o desenvolvimento do projeto! 🚀

Desenvolvedor
Desenvolvido por Salatiel Cristian.

Licença
Este projeto está licenciado sob a licença MIT.
