<div align="center">
  <img src="./preview.png" alt="ElPrimoInstaller Logo" width="170" />
  <h1>ElPrimoInstaller</h1>
  <p><strong>Gestor e instalador automático de Unlockers de DLC — by Mr32</strong></p>
</div>

---

## ¿Qué hace?

**ElPrimoInstaller** detecta automáticamente los juegos instalados en tu PC de **Steam**, **Epic Games**, **Heroic Launcher** y **Ubisoft Connect** (además de cualquier carpeta portátil que añadas a mano), obtiene sus DLCs y te permite instalar, configurar o desinstalar los unlockers con un clic.

Lleva todo integrado en un único ejecutable (`.exe` sobre **.NET 10**): **SmokeAPI**, **CreamAPI**, **Koaloader**, **ScreamAPI**, **Uplay R1 Unlocker** y **Uplay R2 Unlocker**. No hace falta instalar nada aparte.

---

## Novedades principales

- **Motor `SteamKit2` en memoria (PICS)**: escaneo ultrarrápido de metadatos y DLCs ocultos directamente en memoria sin depender de procesos lentos de `steamcmd.exe`.
- **Aviso automático `[Requiere archivos propios]`**: analiza los *depots* del juego y tu manifiesto `.acf` local para avisarte en la lista si un DLC requiere archivos aparte que no tienes instalados en disco.
- **Interfaz en Español e Inglés** (autodetección según el idioma de Windows o selector en *Ajustes*).
- **Buscador en tiempo real** para filtrar juegos o DLCs por nombre o ID al instante.
- **Añadir carpetas manuales y Drag & Drop**: arrastra cualquier carpeta de juego directamente a la ventana o usa el botón *"Añadir carpeta..."*.
- **Acciones rápidas con clic derecho**: *"Iniciar juego"*, *"Verificar archivos en Steam"*, abrir carpetas del juego o consultar SteamDB / ScreamDB.
- **Copia de seguridad de perfil**: exporta e importa toda tu configuración y lista de juegos en un archivo `.json` desde *Ajustes*.
- **Nitidez High-DPI (`PerMonitorV2`)** y modo oscuro pulido para Windows 10/11 (64 bits).

---

## Cómo usarlo paso a paso

1. **Abre `ElPrimoInstaller.exe`** y acepta los permisos de administrador.
2. **Selecciona los juegos** que quieras escanear (o arrastra una carpeta de juego a la ventana).
3. **Marca los juegos y DLCs** que quieras activar.
4. Pulsa **"Generar e Instalar"** y espera a que aparezca la confirmación en verde.
5. *(Opcional)* Haz clic derecho sobre el juego y pulsa **"Iniciar juego"** para probarlo al momento.

### ¿SmokeAPI o CreamAPI? (Juegos de Steam)
- **SmokeAPI (recomendado, activo por defecto)**: desbloquea automáticamente todos los DLCs sin depender de listas manuales y soporta objetos de inventario.
- **CreamAPI**: alternativa clásica mediante `cream_api.ini`. Si algún juego concreto no arranca con *SmokeAPI*, cambia el interruptor superior a *CreamAPI* y vuelve a pulsar *"Generar e Instalar"*.

### ¿Cuándo activar la casilla `Proxy`?
- Si un juego **no trae `steam_api.dll` / `steam_api64.dll`** (aparecerá como *Solo Proxy*) o comprueba si su DLL original ha sido modificada, marca la casilla **`Proxy`** en la fila del juego (por defecto usa `winmm.dll`; puedes cambiar la DLL en el desplegable si hiciera falta).

### Cómo dejar un juego de fábrica
- Marca el juego en la pestaña *Juegos instalados* y pulsa **"Desinstalar seleccionados"**.
- Si es de Steam y quieres asegurarte al 100%, haz clic derecho sobre el juego y pulsa **"Verificar archivos en Steam"**.

---

## Notas importantes

> **Archivos de DLC**: ElPrimoInstaller es un *desbloqueador*, **no descarga archivos de juegos**. En muchos juegos los DLCs ya vienen incluidos dentro del juego base (cosméticos, personajes, modos, desbloqueos) y funcionan al instante. Si un DLC pesa varios GB y se descarga por separado (mapas o expansiones grandes), primero debes copiar esos archivos en la carpeta del juego.

> **Antivirus / Windows Defender**: Como el `.exe` lleva dentro las DLLs de inyección/proxy (*Koaloader*, *SmokeAPI*, etc.), Windows Defender o algún antivirus puede marcar falsos positivos. El propio programa incluye un asistente para añadir la exclusión en Windows Defender automáticamente si bloquea algún archivo al instalar.

---

## Créditos y Agradecimientos

- Basado en el proyecto **[FroggMaster/CreamInstaller](https://github.com/FroggMaster/CreamInstaller)** (y el trabajo previo de la comunidad de *CreamInstaller*).
- Motores integrados: **[SmokeAPI](https://github.com/acidicoala/SmokeAPI)**, **[Koaloader](https://github.com/acidicoala/Koaloader)**, **[ScreamAPI](https://github.com/acidicoala/ScreamAPI)**, **[Uplay R1 Unlocker](https://github.com/acidicoala/UplayR1Unlocker)** y **[Uplay R2 Unlocker](https://github.com/acidicoala/UplayR2Unlocker)** por **[acidicoala](https://github.com/acidicoala)**, y **CreamAPI** por **deadmau5**.
- Edición, mejoras (.NET 10, `SteamKit2` PICS, localización ES/EN, buscador en vivo, carpetas manuales y perfiles) y personalización **by Mr32**.

