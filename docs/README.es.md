# ✂️ Streamer.bot String Replace Helper (`sbot_stringreplace`)

🌐 **Idiomas:** [🇩🇪 Deutsch](README.de.md) · [🇺🇸 English](README.en.md) · **🇪🇸 Español** · [🇫🇷 Français](README.fr.md) · [🇧🇷 Português (BR)](README.pt-br.md) · [🇹🇷 Türkçe](README.tr.md) · [🇳🇱 Nederlands](README.nl.md) · [🇵🇱 Polski](README.pl.md)

![Streamer.bot](https://img.shields.io/badge/Streamer.bot-v1.0.7%2B-blueviolet)
![C#](https://img.shields.io/badge/C%23-7.3%20%2F%20.NET%204.8-blue)
![Idiomas](https://img.shields.io/badge/Idiomas-8%20%2B%20custom-brightgreen)
![Version](https://img.shields.io/badge/Version-v2.1.0-0284c7)
![License](https://img.shields.io/badge/License-Apache--2.0-lightgrey)

> 🧩 **Consejo:** Este plugin también se puede instalar y actualizar con 1 clic mediante **[Streamer.bot Plugin Center](https://github.com/neoshadow02/sbot_plugin_center)**.

Asistente universal de **limpieza y reemplazo de texto** para **Streamer.bot v1.0.7+** con **interfaz gráfica WPF en modo oscuro multilingüe**, **editor de reglas en vivo y sandbox de pruebas**, archivo **`replacements.txt` en caché**, **sistema de 8 idiomas (`+ custom`)** y **actualizador automático de GitHub de doble canal (`Stable` / `Dev` + Rollback)**.

---

## ✨ Características destacadas

- **🖥️ GUI WPF multilingüe en modo oscuro (5 pestañas):** Se inicia automáticamente en el idioma de tu sistema operativo Windows (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; respaldo `en`), guarda tu preferencia y usa inglés como base de la GUI en modo `custom` mientras el chat envía tus textos personalizados.
- **⚡ 3 modos de reemplazo flexibles:** Reemplazo único (`%findText%` / `%replaceText%`), reglas en línea (`%filterRules%`) y archivo `replacements.txt` en caché con salida en `%cleanedText%`.
- **🧹 Limpieza de saltos de línea y espacios:** Reemplaza `\n` literales y reales, maneja `$` de forma literal y reduce espacios múltiples.
- **💾 Persistencia JSON centralizada y copias automáticas:** Guardado atómico en `plugins\sbot_stringreplace\data\settings.json` con rotación de las últimas 10 copias.
- **🔄 Actualizador de GitHub de doble canal (solo Broadcaster):** `!strReplaceUpdate [stable|dev]` y `!strReplaceGetUpdate [force] [full] [stable|dev]` con verificación `SHA256SUMS` y rollback.

---

## 🚀 Inicio rápido e instalación (1 clic)

1. Copia la cadena completa de [`import.sb`](../import.sb) → **Streamer.bot** → **Import** → **Ctrl+V** → **Import**.
2. Abre **`[String Replace] - Core - Main Engine`** → **Execute C# Code** → pestaña **References** → **Find Refs** → **Save and Compile**.
3. Abre **`[String Replace] - Settings GUI - Open GUI`** → clic derecho → **Test Trigger** → ajusta tus reglas → **💾 Guardar**.
4. En **Commands**, activa `!strReplaceUpdate` y `!strReplaceGetUpdate`.

*(Para actualizaciones usa [`update.sb`](../update.sb) con **Overwrite Existing** para conservar tus ajustes y reglas.)*

---

## 🎮 Uso y argumentos

Define argumentos con **Core → Arguments → Set Argument** y ejecuta **`Execute`** en **`[String Replace] - Core - Main Engine`**. Resultado: **`%cleanedText%`**.

| Argumento | Tipo | Descripción |
| :--- | :--- | :--- |
| `%inputText%` | `string` | Texto principal (respaldo: `%rawInput%` → `%message%`). |
| `%findText%` / `%replaceText%` | `string` | Reemplazo único opcional (sin distinción de mayúsculas). |
| `%filterRules%` | `string` | Reglas en línea separadas por `;` o saltos de línea. |
| `%filePath%` | `string` | Ruta opcional a un archivo de reglas personalizado. |
| `%reloadCache%` | `bool` | Fuerza la recarga inmediata desde disco. |
| **`%cleanedText%`** *(Salida)* | `string` | Texto limpio resultante. |

---

## 🌍 Soporte multilingüe (8 idiomas + `custom`)

- **Detección automática del SO:** Se abre automáticamente en el idioma de Windows (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; respaldo `en`).
- **Preferencia guardada:** Al cambiar el idioma en la pestaña **2. Idioma y Textos**, la GUI se actualiza al instante y se guarda al pulsar Guardar.
- **Modo `custom`:** La GUI se muestra en inglés (`en`) mientras los mensajes de chat usan tus textos personalizados.

---

## 📄 Licencia

Licenciado bajo **Apache-2.0** – consulta [LICENSE](../LICENSE).
