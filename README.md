# Nutʒ DSP

Restaurador de bajos para Windows 10 inspirado en los procesadores de car audio: genera una señal de bajos **una octava abajo (−12 semitonos)**, la filtra y la mezcla con el audio original, seguido de un **ecualizador gráfico de 8, 16 o 32 bandas**. Procesa todo el audio del sistema, integrado en Windows a través de [Equalizer APO](https://sourceforge.net/projects/equalizerapo/): sin cables virtuales ni cambiar dispositivos.

## Uso

1. Instala Equalizer APO (si no lo tienes) y marca tus altavoces en su Configurator.
2. Abre `NutzDSP.exe` (la carpeta `plugin` debe quedar junto al exe).
3. Pulsa **ACTIVAR EN WINDOWS**. Puedes cerrar la ventana: el procesado sigue activo.

## Cadena de señal

| Señal | Proceso |
|---|---|
| Bajos | mono → generador de subgraves (DIVISOR / SINTE / PITCH con alineación de fase, afinación −12 ±1 st, estabilizador) → CONTROL DE SUBGRAVES; o modo ORIGINAL: mono sin generador → CONTROL DE GRAVES. Cada sección: filtros de 0 a una frecuencia tope configurable de 40–300 Hz: pasa banda (SWEEP/WIDE) o pasa altos + pasa bajos independientes, pendientes de −6 hasta −100 dB/oct → ganancia −15 a +30 dB |
| Voces | original estéreo → pasa altos de 0 a una frecuencia tope configurable de 50–500 Hz (−6 hasta −100 dB/oct) |
| Salida | suma → EQ de 8, 16 o 32 bandas (20 Hz–20 kHz, ganancia máxima ajustable hasta ±100 dB) → master (con ajuste automático sin clipping) → limitador brickwall opcional (anticipación en rampa + retención, sin recorte) |

## Arquitectura

- `src/Plugin` — plugin VST 2.4 cargado por Equalizer APO dentro de `audiodg.exe`. `VstShim.il` exporta `VSTPluginMain`; el hilo de tiempo real llama a un pequeño stub en código máquina (x64 o x86) que delega el bloque a un hilo de procesado .NET con prioridad MMCSS "Pro Audio".
- Funciona en Windows 10 de 64 bits (`plugin\NutzVST.dll`) y de 32 bits (`plugin\NutzVST32.dll`); el núcleo `NutzCore.dll` es AnyCPU y la app instala el shim que corresponde.
- `src/Common` — DSP (pitch shifter, Butterworth, EQ) y memoria compartida (`C:\ProgramData\NutzDSP\state.bin`) entre la interfaz y el plugin.
- `src/App` — interfaz WinForms (perillas de cristal, redimensionable).

## Compilar

Ejecuta `build.cmd`. Solo usa herramientas incluidas en Windows (.NET Framework 4: `csc.exe` e `ilasm.exe`).

Más detalles en [LEEME.txt](LEEME.txt).
