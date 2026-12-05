# OctaBass DSP

Restaurador de bajos para Windows 10 inspirado en los procesadores de car audio: genera una señal de bajos **una octava abajo (−12 semitonos)**, la filtra y la mezcla con el audio original, seguido de un **ecualizador gráfico de 32 bandas**. Procesa todo el audio del sistema, integrado en Windows a través de [Equalizer APO](https://sourceforge.net/projects/equalizerapo/): sin cables virtuales ni cambiar dispositivos.

## Uso

1. Instala Equalizer APO (si no lo tienes) y marca tus altavoces en su Configurator.
2. Abre `OctaBass.exe` (la carpeta `plugin` debe quedar junto al exe).
3. Pulsa **ACTIVAR EN WINDOWS**. Puedes cerrar la ventana: el procesado sigue activo.

## Cadena de señal

| Señal | Proceso |
|---|---|
| Bajos | mono → generador de subgraves (PITCH con alineación de fase / DIVISOR / SINTE, afinación −12 ±1 st, estabilizador) → pasa bajos 20–100 Hz → pasa altos 0–50 Hz (pendientes −6 a −36 dB/oct) → ganancia ±15 dB |
| Voces | original estéreo → pasa altos 0–100 Hz (−6 a −36 dB/oct) |
| Salida | suma → EQ 32 bandas (20 Hz–20 kHz, ±12 dB) → master → limitador suave |

## Arquitectura

- `src/Plugin` — plugin VST 2.4 cargado por Equalizer APO dentro de `audiodg.exe`. `VstShim.il` exporta `VSTPluginMain`; el hilo de tiempo real llama a un pequeño stub en código máquina x64 que delega el bloque a un hilo de procesado .NET con prioridad MMCSS "Pro Audio".
- `src/Common` — DSP (pitch shifter, Butterworth, EQ) y memoria compartida (`C:\ProgramData\OctaBass\state.bin`) entre la interfaz y el plugin.
- `src/App` — interfaz WinForms (perillas de cristal, redimensionable).

## Compilar

Ejecuta `build.cmd`. Solo usa herramientas incluidas en Windows (.NET Framework 4: `csc.exe` e `ilasm.exe`).

Más detalles en [LEEME.txt](LEEME.txt).
