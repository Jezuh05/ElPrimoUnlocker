<div align="center">
  <img src="./preview.png" alt="ElPrimoUnlocker Logo" width="170" />
  <h1>ElPrimoUnlocker v1.0.0</h1>
  <p><strong>Automatic DLC Unlocker — by Mr32-Dev</strong></p>
</div>

---

## ¿Qué hace?

**ElPrimoUnlocker** detecta automáticamente los juegos instalados en tu PC de **Steam**, **Epic Games**, **Heroic Launcher** y **Ubisoft Connect** (además de cualquier carpeta manual que añadas), obtiene su lista de DLCs y te permite desbloquear, configurar o revertir los unlockers con un clic.

Lleva todos los motores integrados en un único ejecutable autocontenido (`ElPrimoUnlocker.exe` sobre **.NET 10**), sin necesidad de instalar runtimes ni herramientas externas.

---

## Versiones integradas de los Unlockers

Todas las DLLs integradas corresponden a sus últimas versiones oficiales verificadas:

| Unlocker | Plataforma | Versión integrada | Autor |
| :--- | :--- | :---: | :--- |
| **SmokeAPI** | Steam | `v4.1.3` | [acidicoala](https://github.com/acidicoala/SmokeAPI) |
| **CreamAPI** | Steam | `v5.3.0.0` | deadmau5 |
| **Koaloader** | Proxy universal (23 DLLs, 32/64-bit) | `v3.0.4` | [acidicoala](https://github.com/acidicoala/Koaloader) |
| **ScreamAPI** | Epic Online Services | `v4.0.0` | [acidicoala](https://github.com/acidicoala/ScreamAPI) |
| **Uplay R1 Unlocker** | Ubisoft (R1) | `v2.0.0` | [acidicoala](https://github.com/acidicoala/UplayR1Unlocker) |
| **Uplay R2 Unlocker** | Ubisoft Connect (R2) | `v3.0.1` | [acidicoala](https://github.com/acidicoala/UplayR2Unlocker) |

---

## Novedades principales

- **Motor `SteamKit2` en memoria (PICS) con fallback inteligente**: escaneo ultrarrápido de metadatos y DLCs ocultos en memoria sin depender de procesos externos lentos. Si alguna vez falla la conexión PICS, un *circuit breaker* cambia automáticamente y sin bloqueos a WebAPI / SteamCMD.
- **Aviso claro `[Sin archivos del DLC - Instalar manualmente]`**: analiza los *depots* del juego y tu manifiesto `.acf` local para avisarte en la lista (y con tooltip explicativo al pasar el ratón) si un DLC requiere archivos aparte que no vienen incluidos en el juego base.
- **Longevidad con carpeta opcional de DLLs (*Overrides*)**: si en el futuro sale una versión más nueva de SmokeAPI, Koaloader o cualquier otro unlocker, puedes soltar la DLL en `overrides\` junto al `.exe` (o en `C:\ProgramData\ElPrimoUnlocker\Overrides`, accesible desde *Ajustes → Carpeta de DLLs custom*) y el programa la usará automáticamente sin necesidad de recompilarlo.
- **Interfaz en Español e Inglés** (autodetección según el idioma de Windows o selector en *Ajustes*).
- **Buscador en tiempo real** para filtrar juegos o DLCs por nombre o ID al instante.
- **Añadir carpetas manuales y Drag & Drop**: arrastra cualquier carpeta de juego directamente a la ventana o usa el botón *"Añadir carpeta..."*.
- **Acciones rápidas con clic derecho**: *"Iniciar juego"*, *"Verificar archivos en Steam"*, abrir carpetas del juego o consultar SteamDB / ScreamDB.
- **Copia de seguridad de perfil**: exporta e importa toda tu configuración y lista de juegos en un archivo `.json` desde *Ajustes*.
- **Nitidez High-DPI (`PerMonitorV2`)** y modo oscuro pulido para Windows 10/11 (64 bits).

---

## Cómo usarlo paso a paso

1. **Abre `ElPrimoUnlocker.exe`** y acepta los permisos de administrador.
2. **Selecciona los juegos** que quieras escanear (o arrastra una carpeta de juego a la ventana).
3. **Marca los juegos y DLCs** que quieras activar.
4. Pulsa **"Generar e Instalar"** y espera a que aparezca la confirmación en verde.
5. *(Opcional)* Haz clic derecho sobre el juego y pulsa **"Iniciar juego"** para probarlo al momento.

### ¿Qué significa `[Sin archivos del DLC - Instalar manualmente]`?
> **ElPrimoUnlocker es un desbloqueador de licencias, NO descarga archivos de DLC.**
> - Si el DLC ya viene incluido dentro del juego base (cosméticos, personajes, modos, desbloqueos), funcionará al instante.
> - Si aparece la etiqueta **`[Sin archivos del DLC - Instalar manualmente]`**, significa que ese DLC tiene archivos propios independientes (mapas, expansiones grandes, etc.) que no están instalados en tu disco; desbloquear la licencia solo funcionará si instalas esos archivos manualmente en la carpeta del juego.

### ¿SmokeAPI o CreamAPI? (Juegos de Steam)
- **SmokeAPI (recomendado, activo por defecto)**: desbloquea automáticamente todos los DLCs sin depender de listas manuales y soporta objetos de inventario.
- **CreamAPI**: alternativa clásica mediante `cream_api.ini`. Si algún juego concreto no arranca con *SmokeAPI*, cambia el interruptor superior a *CreamAPI* y vuelve a pulsar *"Generar e Instalar"*.

### ¿Cuándo activar la casilla `Proxy`?
- Si un juego **no trae `steam_api.dll` / `steam_api64.dll`** (aparecerá como *Solo Proxy*) o comprueba si su DLL original ha sido modificada, marca la casilla **`Proxy`** en la fila del juego (por defecto usa `winmm.dll`; puedes cambiar la DLL en el desplegable si hiciera falta).

### Cómo dejar un juego de fábrica
- Marca el juego en la pestaña *Juegos instalados* y pulsa **"Desinstalar seleccionados"**.
- Si es de Steam y quieres asegurarte al 100%, haz clic derecho sobre el juego y pulsa **"Verificar archivos en Steam"**.

---

## Carpeta opcional de DLLs personalizadas (Overrides)

Para garantizar la longevidad del proyecto sin depender de actualizaciones, puedes sustituir cualquiera de las DLLs integradas colocando tu propia DLL dentro de `overrides\` junto a `ElPrimoUnlocker.exe` o en `C:\ProgramData\ElPrimoUnlocker\Overrides`:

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

El programa valida la cabecera PE (`MZ`) antes de copiar una DLL personalizada; si un archivo está vacío o dañado, lo ignora con aviso en el log y usa la versión integrada de forma segura.

---

## Antivirus / Windows Defender

Como `ElPrimoUnlocker.exe` es un ejecutable único autocontenido que lleva dentro las DLLs de inyección/proxy (*Koaloader*, *SmokeAPI*, etc.), Windows Defender u otros antivirus pueden mostrar falsos positivos. El propio programa incluye un asistente para añadir la exclusión en Windows Defender automáticamente si bloquea algún archivo al instalar.

---

## Créditos y Agradecimientos

- Basado en el proyecto **[FroggMaster/CreamInstaller](https://github.com/FroggMaster/CreamInstaller)** (y el trabajo previo de la comunidad de *CreamInstaller*).
- Motores integrados: **[SmokeAPI](https://github.com/acidicoala/SmokeAPI)**, **[Koaloader](https://github.com/acidicoala/Koaloader)**, **[ScreamAPI](https://github.com/acidicoala/ScreamAPI)**, **[Uplay R1 Unlocker](https://github.com/acidicoala/UplayR1Unlocker)** y **[Uplay R2 Unlocker](https://github.com/acidicoala/UplayR2Unlocker)** por **[acidicoala](https://github.com/acidicoala)**, y **CreamAPI** por **deadmau5**.
- Reconstrucción (.NET 10, `SteamKit2` PICS, longevidad con overrides, localización ES/EN, buscador en vivo, carpetas manuales y perfiles) y personalización **by Mr32-Dev**.
