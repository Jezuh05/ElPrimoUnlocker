<div align="center">
  <img src="./preview.png" alt="ElPrimoUnlocker Logo" width="160" />
  <h1>ElPrimoUnlocker v1.0.0</h1>
  <p><strong>Automatic DLC Unlocker — by Mr32-Dev</strong></p>
  <p>
    <img alt="Version" src="https://img.shields.io/badge/version-1.0.0-0078D7?style=flat-square" />
    <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10%20WinForms%20x64-512BD4?style=flat-square" />
    <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%2010%2F11-009B3A?style=flat-square" />
    <img alt="License" src="https://img.shields.io/badge/license-GPL--3.0-DA121A?style=flat-square" />
  </p>
</div>

---

## Capturas (Tema oscuro)

<div align="center">
  <img src="./docs/screenshot-main-dark.png" alt="ElPrimoUnlocker - Ventana principal en tema oscuro" width="760" />
  <br />
  <sub><em>Ventana principal: buscador en tiempo real, selector SmokeAPI/CreamAPI, modo Proxy y detección de DLCs sin archivos locales.</em></sub>
  <br /><br />
  <img src="./docs/screenshot-settings-dark.png" alt="ElPrimoUnlocker - Ventana de Ajustes en tema oscuro" width="380" />
  <br />
  <sub><em>Ventana de Ajustes: idioma ES/EN, tema oscuro, exportación/importación de perfil y carpeta de DLLs personalizadas.</em></sub>
</div>

---

## ¿Qué hace y qué NO hace?

### Qué SÍ hace
- **Detecta automáticamente** tus juegos instalados de **Steam**, **Epic Games**, **Heroic Launcher** y **Ubisoft Connect**, además de cualquier carpeta manual que añadas o arrastres a la ventana.
- **Obtiene los metadatos y DLCs** (incluidos DLCs ocultos) directamente en memoria mediante **`SteamKit2` (PICS)**, con fallback automático a WebAPI / SteamCMD.
- **Instala, configura y revierte** con un clic los unlockers de código abierto integrados (sin descargas externas ni runtimes adicionales: un único `ElPrimoUnlocker.exe` autocontenido).
- **Avisa qué DLCs requieren archivos aparte** mostrando `[Sin archivos del DLC - Instalar manualmente]` con un tooltip explicativo al pasar el ratón.

### Qué NO hace
- **NO descarga juegos ni archivos de DLC.** Solo desbloquea licencias mediante configuración de los unlockers integrados.
- Si un DLC ya viene incluido dentro de la instalación base del juego (cosméticos, personajes, modos, desbloqueos), funcionará al instante.
- Si un DLC tiene archivos propios independientes que no están en tu disco (mapas, expansiones de varios GB), el programa lo marcará como **`[Sin archivos del DLC - Instalar manualmente]`** y solo funcionará si instalas esos archivos manualmente en la carpeta del juego.

---

## Versiones integradas de los Unlockers

Todas las DLLs embebidas corresponden a sus últimas versiones oficiales verificadas:

| Unlocker | Plataforma | Versión integrada | Autor |
| :--- | :--- | :---: | :--- |
| **SmokeAPI** | Steam | `v4.1.3` | [acidicoala](https://github.com/acidicoala/SmokeAPI) |
| **CreamAPI** | Steam | `v5.3.0.0` | deadmau5 |
| **Koaloader** | Proxy universal (23 DLLs, 32/64-bit) | `v3.0.4` | [acidicoala](https://github.com/acidicoala/Koaloader) |
| **ScreamAPI** | Epic Online Services | `v4.0.0` | [acidicoala](https://github.com/acidicoala/ScreamAPI) |
| **Uplay R1 Unlocker** | Ubisoft (R1) | `v2.0.0` | [acidicoala](https://github.com/acidicoala/UplayR1Unlocker) |
| **Uplay R2 Unlocker** | Ubisoft Connect (R2) | `v3.0.1` | [acidicoala](https://github.com/acidicoala/UplayR2Unlocker) |

---

## Características principales

- **Motor `SteamKit2` en memoria (PICS) con *circuit breaker***: escaneo ultrarrápido sin procesos externos; si alguna vez falla PICS, cae de forma instantánea y silenciosa a WebAPI / SteamCMD sin bloqueos.
- **Longevidad con carpeta de DLLs (*Overrides*)**: si en el futuro sale una versión más nueva de SmokeAPI, Koaloader o cualquier otro unlocker, puedes colocar la DLL en `overrides\` junto al `.exe` o en `C:\ProgramData\ElPrimoUnlocker\Overrides` (*Ajustes → Carpeta de DLLs custom*) sin necesidad de recompilar el programa.
- **Interfaz bilingüe Español / Inglés** con autodetección del idioma de Windows y tooltips traducidos.
- **Buscador en tiempo real** por nombre o ID de juego y DLC.
- **Añadir carpetas manuales y Drag & Drop** directamente sobre la ventana.
- **Menú contextual rápido**: *"Iniciar juego"*, *"Verificar archivos en Steam"*, abrir carpeta del juego, actualizar caché del juego o consultar SteamDB / ScreamDB.
- **Copia de seguridad de perfil**: exporta e importa ajustes, juegos instalados, proxies y carpetas manuales en JSON.
- **High-DPI (`PerMonitorV2`)** y modo oscuro nativo en Windows 10/11 (64 bits).

---

## Cómo usarlo en 3 pasos

1. **Abre `ElPrimoUnlocker.exe`** y acepta los permisos de administrador.
2. **Selecciona los juegos y DLCs** que quieras desbloquear *(si algún juego no carga en modo directo o aparece como "Solo Proxy", activa la casilla **`Proxy`** en su fila)*.
3. Pulsa **"Generar e Instalar"** y espera la confirmación en verde.

> **Cómo dejar un juego de fábrica:** márcalo en *Juegos instalados* y pulsa **"Desinstalar seleccionados"** (en Steam también puedes hacer clic derecho → *"Verificar archivos en Steam"*).

---

## Carpeta opcional de DLLs personalizadas (Overrides)

Para sustituir cualquier DLL embebida por una versión futura, colócala en `overrides\` junto a `ElPrimoUnlocker.exe` o en `C:\ProgramData\ElPrimoUnlocker\Overrides`:

```text
Overrides/
├── SmokeAPI/
│   ├── steam_api.dll
│   └── steam_api64.dll
├── CreamAPI/
│   ├── steam_api.dll
│   └── steam_api64.dll
├── ScreamAPI/
│   ├── EOSSDK-Win32-Shipping.dll
│   └── EOSSDK-Win64-Shipping.dll
├── UplayR1/
│   ├── uplay_r1_loader.dll
│   └── uplay_r1_loader64.dll
├── UplayR2/
│   ├── upc_r2_loader.dll
│   └── upc_r2_loader64.dll
└── Koaloader/
    └── version-64/
        └── version.dll
```

El programa verifica la cabecera PE (`MZ`) antes de usar cualquier DLL personalizada; si un archivo estuviera vacío o dañado, lo ignora de forma segura y usa la versión integrada.

---

## Aviso sobre Antivirus / Windows Defender

Al tratarse de un ejecutable autocontenido (`.NET 10` *single-file*) que incluye internamente DLLs de proxy/inyección (*SmokeAPI*, *Koaloader*, *CreamAPI*, etc.), Windows Defender u otros antivirus pueden mostrar falsos positivos. El código fuente es completamente abierto para que cualquiera pueda revisarlo o compilarlo, y el propio programa incluye un asistente para añadir la exclusión en Windows Defender si bloquea algún archivo al instalar.

---

## Créditos y Agradecimientos

- Basado en el proyecto **[FroggMaster/CreamInstaller](https://github.com/FroggMaster/CreamInstaller)** y el trabajo previo de la comunidad de *CreamInstaller*.
- Unlockers integrados: **[SmokeAPI](https://github.com/acidicoala/SmokeAPI)**, **[Koaloader](https://github.com/acidicoala/Koaloader)**, **[ScreamAPI](https://github.com/acidicoala/ScreamAPI)**, **[Uplay R1 Unlocker](https://github.com/acidicoala/UplayR1Unlocker)** y **[Uplay R2 Unlocker](https://github.com/acidicoala/UplayR2Unlocker)** por **[acidicoala](https://github.com/acidicoala)**, y **CreamAPI** por **deadmau5**.
- Reconstrucción (.NET 10, `SteamKit2` PICS, longevidad con overrides, localización ES/EN, buscador en vivo, carpetas manuales, perfiles y diseño) **by Mr32-Dev**.

---

## Licencia

Este proyecto se distribuye bajo la licencia **GNU General Public License v3.0 (GPL-3.0)**, respetando la licencia original del proyecto base. Consulta el archivo [LICENSE](./LICENSE) para más detalles.
