# Instalación de Jeannot (en español)

Jeannot es un servidor MCP: le permite a un asistente de IA (Claude Code o Claude Desktop) manejar SolidWorks en tu PC.
Lleva unos 10 minutos y no hace falta programar.

## Qué necesitás
- Windows 10 u 11 de 64 bits.
- SolidWorks instalado y con licencia. Se probó con SolidWorks 2026 en español.
- **Claude Code** (extensión de VS Code o terminal) o **Claude Desktop**.

## 1. Descargar
1. Entrá a https://github.com/detune-labo/jeannot-mcp/releases y bajá el archivo `jeannot-mcp-<versión>.zip` de la última versión.
2. **Desbloquealo:** clic derecho sobre el zip → **Propiedades** → tildá **Desbloquear** (abajo a la derecha) → Aceptar.
   Sin este paso, Windows puede impedir que el programa arranque.

## 2. Descomprimir
Clic derecho sobre el zip → **Extraer todo…** → en la ruta de destino escribí `C:\Tools\jeannot-mcp` → Extraer.

Tiene que quedar así:
```
C:\Tools\jeannot-mcp\
    bin\jeannot.exe
    knowledge\        (guías y recetas: no la borres ni la muevas)
    docs\
    README.md ...
```
Podés usar otra carpeta, pero `bin` y `knowledge` tienen que quedar juntas, y en los pasos siguientes usás tu ruta.

## 3. Registrarlo en tu cliente
**Claude Code:** abrí una terminal (PowerShell) y corré:
```
claude mcp add jeannot --scope user -- "C:\Tools\jeannot-mcp\bin\jeannot.exe"
```
Con `--scope user` queda disponible en todos tus proyectos. Después recargá VS Code (Ctrl+Shift+P → *Developer: Reload Window*) o abrí una sesión nueva.

**Claude Desktop:** Configuración → Desarrollador → **Editar configuración**. Se abre `claude_desktop_config.json`; dejalo así (si ya tenías otros servidores, agregá solo el bloque `jeannot`):
```json
{ "mcpServers": { "jeannot": { "command": "C:\\Tools\\jeannot-mcp\\bin\\jeannot.exe", "args": [] } } }
```
Guardá y reiniciá Claude Desktop. En el JSON las barras van dobles (`\\`).

## 4. Probarlo
1. Abrí SolidWorks. Si está cerrado, Jeannot lo abre solo.
2. En Claude escribí: **"Usá jeannot: mostrame sw_status"**. Tiene que responder con la versión de SolidWorks y los documentos abiertos.
3. Probá algo real: *"Modelá una placa de 80 × 50 × 12 mm con un agujero Ø20 centrado, totalmente definida, y mostrame una vista isométrica."*

## La ventana de progreso
Mientras el agente trabaja aparece una ventanita en la esquina inferior derecha (no te saca el foco ni tapa las capturas):
- **qué está haciendo**, en qué paso va, una barra y **cuánto falta** (se ajusta con lo que tardan los pasos reales);
- **Detener**: el agente termina la acción en curso y frena antes de la siguiente; después te cuenta qué hizo y qué falta;
- **Enseñar**: si el agente no sabe hacer algo (o querés mostrarle tu forma), apretá Enseñar, hacelo a mano en SolidWorks,
  escribí en una línea qué hiciste y apretá **Listo**. El agente lee lo que SolidWorks registró y lo guarda como receta.
  A veces es el agente el que te pide la demostración: la ventana te dice qué hacer y espera tu Listo.
  Si el agente estaba esperando tu mensaje, escribile cualquier cosa en el chat para que vea la demostración;
- **Opinar sobre Jeannot**: abre el repositorio para dejar un comentario o una idea. Nos sirve mucho.

También hay un ícono en la bandeja del sistema (junto al reloj) con las mismas opciones, aunque el agente no esté trabajando.

## 5. Opcional (recomendado)
- **Índice de la ayuda:** la primera vez, Jeannot indexa la ayuda que viene con SolidWorks (API, ayuda de usuario y tutoriales) para poder consultarla.
  Lo hace solo en segundo plano. Si preferís hacerlo de una vez (10 a 40 minutos), corré:
  ```
  C:\Tools\jeannot-mcp\bin\jeannot.exe --index
  ```
- **Carpeta de trabajo:** por defecto Jeannot guarda y exporta solo dentro de `Documentos\jeannot`. Para cambiarla, copiá `jeannot.config.example.json`
  como `jeannot.config.json` en `C:\Tools\jeannot-mcp\` y editalo:
  ```json
  { "workspace": "C:\\Users\\vos\\Documents\\cad", "readOnly": ["C:\\Users\\vos\\Documents\\cad\\entregados"] }
  ```
  Los archivos de las carpetas `readOnly` (y de sus subcarpetas) se abren siempre en solo lectura y nunca se modifican.
- **Una configuración por proyecto:** en el `.mcp.json` del proyecto, agregá `"env": { "JEANNOT_CONFIG": "<ruta>\\jeannot.config.json" }`
  junto a `"command"`; ese archivo se lee antes que el compartido (sus rutas relativas son relativas a él).
- **Instrucciones para el agente:** pegá el bloque de [agent-instructions.md](agent-instructions.md) en el `CLAUDE.md` del proyecto donde lo uses.

## Problemas comunes
| Síntoma | Solución |
|---|---|
| Claude no muestra las herramientas `sw_*` | Revisá la ruta del exe en el comando o en el JSON, y recargá o reiniciá el cliente. En Claude Code, `/mcp` muestra el estado. |
| Lo registraste en el `.mcp.json` de un proyecto y no aparece en `/mcp` | Claude Code pide aprobar los servidores de proyecto y la extensión de VS Code a veces no muestra el aviso. Agregá `"enabledMcpjsonServers": ["jeannot"]` en `.claude\settings.local.json` del proyecto y recargá la ventana, o registralo con `claude mcp add --scope user` (paso 3). |
| "SOLIDWORKS not found" | Agregá `"solidworks": "C:\\Program Files\\SOLIDWORKS Corp\\SOLIDWORKS"` (tu carpeta de instalación) en `jeannot.config.json`. |
| Windows bloquea el programa | Te faltó desbloquear el zip (paso 1): borrá la carpeta, desbloquealo y extraé de nuevo. |
| Simulation, Flow u otro módulo "no responde" | Seguramente el complemento está apagado. Pedile a Claude que use `sw_addin` para encenderlo. |
| Las capturas salen en blanco | SolidWorks no tiene que estar minimizado. |
| No querés ver la ventanita de progreso | Agregá `"progress": "off"` en `jeannot.config.json`. Con la × se oculta hasta la próxima tarea. |
| Aparece una ventana de SolidWorks ("se deben guardar todos los documentos", avisos) | No hace falta que la aceptes: Jeannot la responde sola a los 3 segundos y lo informa. Solo acepta "guardar todo" si todos los documentos abiertos están guardados en la carpeta de trabajo; si no, cancela. |

## Actualizar o desinstalar
- **Actualizar:** cerrá Claude (o la ventana de VS Code), bajá el zip nuevo, desbloquealo y extraelo encima en `C:\Tools\jeannot-mcp`.
- **Desinstalar:** `claude mcp remove jeannot` (o sacá el bloque del JSON de Claude Desktop). Después borrá `C:\Tools\jeannot-mcp` y `%LOCALAPPDATA%\jeannot`
  (ahí están el índice y las recetas que aprendió).

¿Dudas o errores? Abrí un *issue* en https://github.com/detune-labo/jeannot-mcp/issues con la versión de SolidWorks y lo que respondió la herramienta.
