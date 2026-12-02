<p align="center">
  <img src="assets/readme/banner@2x.png" alt="Wattcher" width="840">
</p>

<p align="center">
  A bateria do mouse, do teclado e dos fones sem fio, sempre à vista na barra de tarefas do Windows.
</p>

---

Cada fabricante tem o seu programa (G HUB, Synapse, iCUE…) e nenhum mostra a bateria num lugar que você veja sem abrir nada. O **Wattcher** junta tudo num widget pequeno, dentro da barra de tarefas, ao lado do relógio: o símbolo de cada aparelho e a porcentagem. Um clique abre os detalhes, e um aviso aparece quando alguma bateria está acabando.

<p align="center">
  <img src="assets/readme/destaque.png" alt="Widget do Wattcher na barra de tarefas, com o painel de detalhes aberto" width="840">
</p>

## Recursos

- **Widget na barra de tarefas.** O símbolo e a porcentagem de cada aparelho, encostados na bandeja, no mesmo traço dos ícones do Windows 11. O número fica vermelho quando a carga está baixa e um raio aparece quando o aparelho está carregando.

  <img src="assets/readme/widget-barra.png" alt="Widget na barra de tarefas" width="640">

- **Painel de detalhes.** Um clique no widget abre um painel no estilo do Windows 11, com um cartão por aparelho. Nos AirPods ele mostra o fone esquerdo, o direito e o estojo separados.

  <img src="assets/readme/painel.png" alt="Painel de detalhes" width="340">

- **Aviso de bateria baixa.** Uma notificação aos 20% e outra aos 10%. Ela só avisa de novo depois que o aparelho for carregado.

  <img src="assets/readme/aviso.png" alt="Notificação de bateria baixa" width="400">

- **Leve e sem instalação de nada.** Um único `.exe`, sem serviços em segundo plano e sem depender dos programas dos fabricantes. Funciona junto com eles.
- **Tema claro e escuro**, seguindo o do Windows.
- **Opções no botão direito:** escolher quais aparelhos aparecem, mostrar ou esconder o widget, usar ícones de pilha na bandeja no lugar do widget e iniciar com o Windows.

## Aparelhos suportados

| Tipo | Como o Wattcher lê a bateria | Observações |
|---|---|---|
| Bluetooth LE (teclados, mouses, controles) | Serviço padrão de bateria do Bluetooth (GATT `0x180F`) | Qualquer aparelho que informe a bateria pelo padrão Bluetooth |
| Logitech com receptor (LIGHTSPEED, Unifying, Bolt) | Protocolo HID++ 2.0, direto do receptor | O mouse para de responder quando "dorme"; o Wattcher mostra a última leitura e atualiza assim que ele acorda |
| AirPods | Anúncios Bluetooth da Apple (os mesmos que o iPhone usa ao abrir o estojo) | Passos de 10%; o estojo só aparece quando está aberto |

Testado com Logitech G502 X LIGHTSPEED, teclado Bluetooth LE e AirPods Pro. Outros aparelhos que seguem esses padrões devem funcionar. Se o seu não aparecer, abra uma issue com o modelo.

## Requisitos

- Windows 11, 64 bits (testado). No Windows 10 deve funcionar, mas ainda não foi testado.
- .NET Framework 4.8, que já vem no Windows.

## Como usar

1. Baixe o `Wattcher.exe` na página de [Releases](../../releases) e execute.
2. O widget aparece na barra de tarefas, à esquerda da bandeja.
3. Clique no widget para ver os detalhes. Clique com o botão direito para as opções, incluindo **Iniciar com o Windows**.

As opções e as últimas leituras ficam em `%APPDATA%\Wattcher`.

## Compilar a partir do código

Não precisa instalar nada: o projeto usa o compilador C# que já vem no Windows.

```powershell
.\build.ps1
```

O executável sai em `bin\Wattcher.exe`. Para um diagnóstico das leituras no console, use `.\build.ps1 -Teste` e rode `bin\WattcherTeste.exe`.

### Estrutura

```
src/            código do app (C#, .NET Framework, WinForms)
assets/brand/   logo, ícones e imagens para a Microsoft Store
assets/readme/  imagens deste README
tools/          geradores da marca (Marca.cs) e das imagens do README (Readme.cs)
docs/           anotações (publicação na Microsoft Store)
```

## Como funciona o widget

O Windows 11 não tem uma forma oficial de colocar conteúdo dentro da barra de tarefas. O Wattcher faz como outros utilitários conhecidos: cria uma janela transparente e a coloca dentro da própria barra, ao lado da bandeja. Funciona bem, mas uma atualização grande do Windows pode desalinhar o widget. Se isso acontecer, dá para voltar aos ícones de pilha na bandeja pelo menu do botão direito.

## Privacidade

O Wattcher não se conecta à internet e não coleta nem envia nenhum dado. Ele só lê, no próprio PC, a bateria dos aparelhos conectados.

## Contribuindo

Issues e pull requests são bem-vindos, principalmente para suportar novos aparelhos. Ao relatar um aparelho que não aparece, inclua o modelo e a saída do `WattcherTeste.exe`.

## Licença

O código do Wattcher está sob a [PolyForm Noncommercial 1.0.0](LICENSE.md). Em resumo:

- **Pode:** usar, estudar, modificar e compartilhar o Wattcher para fins **não comerciais** (uso pessoal, estudo, hobby, organizações sem fins lucrativos, instituições de ensino).
- **Não pode:** vender, incluir em produto ou serviço pago, ou usar com fins comerciais sem autorização.
- Ao compartilhar, mantenha o aviso de copyright e a licença.

Este é um projeto de código-fonte disponível, não "open source" no sentido da OSI. Para uso comercial, entre em contato.

## Marca

O nome **Wattcher** e o logo (as barras de carga) são marcas do projeto e **não** estão cobertos pela licença do código. Versões modificadas ou redistribuídas não podem usar o nome nem o logo, nem dar a entender que são a versão oficial.
