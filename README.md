<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/brand/svg/wattcher-logo.svg">
    <img alt="Wattcher" src="assets/brand/svg/wattcher-logo-claro.svg" height="64">
  </picture>
</p>

<p align="center">
  A bateria dos seus periféricos sem fio, direto na barra de tarefas do Windows.
</p>

<p align="center">
  <a href="../../releases/latest"><img alt="Versão" src="https://img.shields.io/github/v/release/biancadcastro/Wattcher?label=vers%C3%A3o&color=6CCB5F"></a>
  <img alt="Windows 11" src="https://img.shields.io/badge/Windows-11-14141B">
  <a href="LICENSE.md"><img alt="Licença" src="https://img.shields.io/badge/licen%C3%A7a-PolyForm%20Noncommercial-14141B"></a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: light)" srcset="assets/readme/widget-barra-claro.png">
    <img alt="Widget do Wattcher na barra de tarefas" src="assets/readme/widget-barra.png" width="470">
  </picture>
</p>

Cada fabricante tem o seu programa, e nenhum mostra a bateria num lugar que você veja sem abrir nada. O Wattcher junta todos os seus aparelhos num widget discreto ao lado do relógio, com um painel de detalhes e um aviso quando alguma bateria está acabando.

## Recursos

- **Widget na barra de tarefas** com o símbolo e a porcentagem de cada aparelho (mouse, teclado, fone, controle, caixa de som), no traço dos ícones do Windows 11.
- **Painel de detalhes** com um cartão por aparelho; nos fones, cada lado e o estojo separados.
- **Aviso de bateria baixa** aos 20% e aos 10%.
- **Leve:** um único `.exe`, sem instalação e sem depender dos programas dos fabricantes.
- **Tema claro e escuro**, seguindo o Windows.

<table>
  <tr>
    <td align="center" width="50%">
      <picture>
        <source media="(prefers-color-scheme: light)" srcset="assets/readme/painel-claro.png">
        <img alt="Painel de detalhes" src="assets/readme/painel.png" width="300">
      </picture>
      <br><sub>Painel de detalhes</sub>
    </td>
    <td align="center" width="50%">
      <picture>
        <source media="(prefers-color-scheme: light)" srcset="assets/readme/aviso-claro.png">
        <img alt="Aviso de bateria baixa" src="assets/readme/aviso.png" width="340">
      </picture>
      <br><sub>Aviso de bateria baixa</sub>
    </td>
  </tr>
</table>

## Aparelhos suportados

| Aparelhos | Como a bateria é lida | Situação |
|---|---|---|
| **Qualquer aparelho Bluetooth** que mostre a bateria nas Configurações do Windows: fones, headsets, caixas de som, controles, mouses, teclados, canetas | Serviço padrão de bateria do Bluetooth e informação do próprio Windows (Bluetooth clássico e LE) | Testado |
| **Logitech** com receptor LIGHTSPEED, Unifying ou Bolt | Protocolo HID++ 2.0 | Testado |
| **AirPods e Beats** | Anúncios Bluetooth da Apple (fone esquerdo, direito e estojo), em passos de 10% | Testado |
| **Controles Xbox** e compatíveis | API de controles de jogo do Windows | Experimental |
| **DualSense e DualShock 4** (cabo USB) | Relatório do controle | Experimental |
| **Razer** sem fio (mouses, teclados e fones) | Protocolo do fabricante, só leitura | Experimental |
| **Receptores USB sem fio** de outras marcas que sigam o padrão HID de bateria | Padrão HID (*Battery Strength*) | Experimental |

**Experimental** quer dizer que segue o protocolo conhecido, mas ainda não foi confirmado com o aparelho em mãos. Se o seu aparelho funcionar, ou não aparecer, [abra uma issue](../../issues/new) com o modelo e a saída do `WattcherTeste.exe`.

Alguns receptores 2.4 GHz usam protocolos fechados que não seguem nenhum padrão. Nesses casos, se o aparelho também tiver Bluetooth, usá-lo pelo Bluetooth funciona.

## Instalação

1. Baixe o `Wattcher.exe` na [última versão](../../releases/latest).
2. Execute. O widget aparece à esquerda da bandeja.
3. Clique no widget para ver os detalhes; o botão direito traz as opções, como **Iniciar com o Windows**.

Requer Windows 11, 64 bits. O .NET Framework 4.8 já vem no Windows.

<details>
<summary><b>Compilar a partir do código</b></summary>

<br>

Não precisa instalar nada: o projeto usa o compilador C# que já vem no Windows.

```powershell
.\build.ps1          # gera bin\Wattcher.exe
.\build.ps1 -Teste   # gera bin\WattcherTeste.exe, que lista as leituras no console
```

| Pasta | Conteúdo |
|---|---|
| `src/` | Código do app (C#, .NET Framework, WinForms) |
| `assets/` | Logo, ícones, imagens da Microsoft Store e deste README |
| `tools/` | Geradores da marca e das imagens do README |
| `docs/` | Anotações do projeto |

</details>

<details>
<summary><b>Como o widget entra na barra de tarefas</b></summary>

<br>

O Windows 11 não tem uma forma oficial de colocar conteúdo dentro da barra de tarefas. O Wattcher cria uma janela transparente e a coloca dentro da própria barra, ao lado da bandeja, como fazem outros utilitários. Uma atualização grande do Windows pode desalinhar o widget; nesse caso, o menu do botão direito permite usar ícones na bandeja no lugar dele.

</details>

## Privacidade

O Wattcher não se conecta à internet e não coleta nenhum dado. Ele só lê, no próprio PC, a bateria dos aparelhos conectados. Veja a [política de privacidade](PRIVACY.md).

## Licença

Código sob a [PolyForm Noncommercial 1.0.0](LICENSE.md): livre para uso pessoal, estudo e fins não comerciais; uso comercial só com autorização. O nome **Wattcher** e o logo não fazem parte da licença e não podem ser usados em versões modificadas.
