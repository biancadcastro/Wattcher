# Wattcher na Microsoft Store

Anotações para publicar o Wattcher na Microsoft Store. Nada disso foi feito ainda; é o mapa do que falta.

## O que já está pronto

Gerado por `tools/Marca.cs` e `tools/Readme.cs` (rodar de novo regenera tudo a partir da mesma geometria):

| Para quê | Arquivos |
|---|---|
| Imagens do pacote MSIX (tiles, logo da Store, splash) | `assets/brand/store/*.scale-100/125/150/200/400.png` |
| Ícone da barra de tarefas e do Iniciar em tamanhos exatos | `assets/brand/store/Square44x44Logo.targetsize-*.png` (com `_altform-unplated` e `_altform-lightunplated`) |
| Logo da listagem na Store (1:1) | `assets/brand/store/StoreListing-300x300.png` |
| Ícone do `.exe` | `assets/brand/wattcher.ico` (16 a 256 px) |
| Capturas de tela da listagem (mínimo 1366 × 768) | `assets/readme/destaque.png` (2560 × 1440), `painel.png`, `aviso.png`, `widget-barra.png` |

## O que precisa mudar no app

1. **Empacotar como MSIX.** O app é Win32 (.NET Framework), então entra como "aplicativo de área de trabalho empacotado", com a capacidade `runFullTrust`. Precisa do `AppxManifest.xml` apontando para as imagens de `assets/brand/store`, e das ferramentas `makeappx` e `signtool` (vêm com o Windows SDK) ou do MSIX Packaging Tool.
2. **Iniciar com o Windows.** Dentro do MSIX, a chave `HKCU\...\Run` que o app usa hoje não vale. Precisa trocar pela extensão `windows.startupTask` no manifesto e pela API `StartupTask` para ligar e desligar.
3. **Pasta de dados.** `%APPDATA%\Wattcher` continua funcionando (o Windows redireciona para a pasta do pacote), mas some se o app for desinstalado. É o comportamento esperado pela Store.
4. **Versão.** O MSIX usa versão em 4 partes (`1.0.0.0`), a mesma do `AssemblyInfo.cs`. Subir as duas juntas a cada envio.

## Riscos de certificação para checar antes

- **Widget dentro da barra de tarefas.** Ele funciona colando uma janela dentro da barra do Windows, o que não é uma API oficial. A certificação pode questionar ou reprovar. Se acontecer, a versão da Store pode sair com as pilhas na bandeja (já existe a opção no menu) e o widget fica só na versão do GitHub.
- **Leitura de dispositivos.** O app lê HID (receptor Logitech) e Bluetooth LE. Como `runFullTrust`, isso funciona, mas a listagem precisa explicar por que o app acessa esses dispositivos.
- **Política de privacidade.** A Store exige um link de política de privacidade. O Wattcher não envia nada para fora do PC; basta uma página curta dizendo isso (pode ser no próprio GitHub).
- **Marcas nas capturas de tela.** As imagens usam nomes reais de aparelhos (G502 X LIGHTSPEED, AirPods Pro). Para a Store, é mais seguro regerar com nomes genéricos (por exemplo "Mouse sem fio", "Fones Bluetooth"): é só trocar os nomes em `Sample()` no `tools/Readme.cs`.
- **Fonte do logo.** O nome "Wattcher" no logo foi convertido em contorno a partir da Segoe UI Variable (fonte da Microsoft). Para uso como marca vale confirmar a licença, ou trocar por uma fonte livre (por exemplo Inter ou Manrope) e regerar.

## Passos na Partner Center

1. Criar a conta de desenvolvedor (conferir a taxa e as regras atuais da conta individual).
2. Reservar o nome **Wattcher**.
3. Preencher a listagem: descrição, capturas de tela, logo, política de privacidade, faixa etária.
4. Enviar o `.msix` assinado e aguardar a certificação.
