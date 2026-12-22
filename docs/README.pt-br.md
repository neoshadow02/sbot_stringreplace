# ✂️ Streamer.bot String Replace Helper (`sbot_stringreplace`)

🌐 **Idiomas:** [🇩🇪 Deutsch](README.de.md) · [🇺🇸 English](README.en.md) · [🇪🇸 Español](README.es.md) · [🇫🇷 Français](README.fr.md) · **🇧🇷 Português (BR)** · [🇹🇷 Türkçe](README.tr.md) · [🇳🇱 Nederlands](README.nl.md) · [🇵🇱 Polski](README.pl.md)

![Streamer.bot](https://img.shields.io/badge/Streamer.bot-v1.0.7%2B-blueviolet)
![C#](https://img.shields.io/badge/C%23-7.3%20%2F%20.NET%204.8-blue)
![Idiomas](https://img.shields.io/badge/Idiomas-8%20%2B%20custom-brightgreen)
![Version](https://img.shields.io/badge/Version-v2.1.0-0284c7)
![License](https://img.shields.io/badge/License-Apache--2.0-lightgrey)

> 🧩 **Dica:** Este plugin também pode ser instalado e atualizado com 1 clique pelo **[Streamer.bot Plugin Center](https://github.com/neoshadow02/sbot_plugin_center)**.

Auxiliar universal de **limpeza e substituição de texto** para **Streamer.bot v1.0.7+** com **interface WPF modo escuro multilíngue**, **editor de regras ao vivo e sandbox de testes**, **`replacements.txt` em cache**, **sistema de 8 idiomas (`+ custom`)** e **atualizador automático do GitHub de canal duplo (`Stable` / `Dev` + Rollback)**.

---

## ✨ Destaques

- **🖥️ GUI WPF multilíngue em modo escuro (5 abas):** Inicia automaticamente no idioma de exibição do Windows (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; padrão `en`), salva sua escolha e usa inglês como base da GUI no modo `custom` enquanto o chat usa seus textos personalizados.
- **⚡ 3 modos flexíveis de substituição:** Substituição única (`%findText%` / `%replaceText%`), regras inline (`%filterRules%`) e `replacements.txt` em cache com saída em `%cleanedText%`.
- **🧹 Limpeza de quebras de linha e espaços:** Substitui `\n` literais e reais, trata `$` literalmente e reduz múltiplos espaços.
- **💾 Persistência JSON centralizada e backups automáticos:** Salvamento atômico em `plugins\sbot_stringreplace\data\settings.json` com rotação dos últimos 10 backups.
- **🔄 Atualizador GitHub de canal duplo (apenas Broadcaster):** `!strReplaceUpdate [stable|dev]` e `!strReplaceGetUpdate [force] [full] [stable|dev]` com verificação `SHA256SUMS` e rollback.

---

## 🚀 Início rápido e instalação (1 clique)

1. Copie a string completa de [`import.sb`](../import.sb) → **Streamer.bot** → **Import** → **Ctrl+V** → **Import**.
2. Abra **`[String Replace] - Core - Main Engine`** → **Execute C# Code** → aba **References** → **Find Refs** → **Save and Compile**.
3. Abra **`[String Replace] - Settings GUI - Open GUI`** → clique direito → **Test Trigger** → ajuste as regras → **💾 Salvar**.
4. Em **Commands**, ative `!strReplaceUpdate` e `!strReplaceGetUpdate`.

*(Para atualizações, prefira [`update.sb`](../update.sb) com **Overwrite Existing** para manter todas as suas configurações e regras.)*

---

## 🎮 Uso e argumentos

Defina os argumentos via **Core → Arguments → Set Argument** e chame **`Execute`** em **`[String Replace] - Core - Main Engine`**. Resultado: **`%cleanedText%`**.

| Argumento | Tipo | Descrição |
| :--- | :--- | :--- |
| `%inputText%` | `string` | Texto principal (fallback: `%rawInput%` → `%message%`). |
| `%findText%` / `%replaceText%` | `string` | Substituição única opcional (insensível a maiúsculas). |
| `%filterRules%` | `string` | Regras inline separadas por `;` ou quebras de linha. |
| `%filePath%` | `string` | Caminho opcional para um arquivo de regras personalizado. |
| `%reloadCache%` | `bool` | Força o recarregamento imediato do disco. |
| **`%cleanedText%`** *(Saída)* | `string` | Texto limpo resultante. |

---

## 🌍 Suporte multilíngue (8 idiomas + `custom`)

- **Detecção automática do SO:** Inicia automaticamente no idioma do Windows (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; padrão `en`).
- **Preferência salva:** Alterar o idioma na aba **2. Idioma e Textos** atualiza a GUI ao vivo e salva ao clicar em Salvar.
- **Modo `custom`:** Exibe a GUI em inglês (`en`) enquanto o chat envia suas mensagens personalizadas.

---

## 📄 Licença

Licenciado sob **Apache-2.0** – veja [LICENSE](../LICENSE).
