using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

namespace Nutz
{
    /// <summary>
    /// Idioma de la interfaz: español (original), inglés y francés.
    /// Los textos se escriben en español en el código y se traducen con L.T() al mostrarse;
    /// descripciones (tooltips), etiquetas y títulos de ventana se registran para re-traducirse
    /// al instante cuando se cambia de idioma.
    /// </summary>
    public static class L
    {
        public static string Code = "es";            // "es", "en" o "fr"
        public static event EventHandler Changed;
        static readonly ToolTip shared = new ToolTip { InitialDelay = 900, AutoPopDelay = 9000 };

        public static void Set(string code)
        {
            if (code != "en" && code != "fr") code = "es";
            if (code == Code) return;
            Code = code;
            foreach (var t in tips) t.Apply();
            foreach (var b in binds) b.Apply();
            var h = Changed;
            if (h != null) h(null, EventArgs.Empty);
        }

        /// <summary>Traduce un texto escrito en español. Si no está en el diccionario, traduce por partes
        /// (separadas por "·") y por palabras; lo que no conoce (números, unidades) lo deja igual.</summary>
        public static string T(string es)
        {
            if (es == null || Code == "es" || es.Length == 0) return es;
            string r;
            if (Lookup(es, out r)) return r;
            if (es.IndexOf('·') >= 0)
            {
                var sb = new StringBuilder();
                int start = 0;
                for (int i = 0; i <= es.Length; i++)
                {
                    if (i < es.Length && es[i] != '·') continue;
                    string part = es.Substring(start, i - start);
                    sb.Append(Piece(part));
                    if (i < es.Length) sb.Append('·');
                    start = i + 1;
                }
                return sb.ToString();
            }
            return Words(es);
        }

        static string Piece(string part)
        {
            string trimmed = part.Trim();
            if (trimmed.Length == 0) return part;
            int lead = part.IndexOf(trimmed, StringComparison.Ordinal);
            string tr;
            if (!Lookup(trimmed, out tr)) tr = Words(trimmed);
            return part.Substring(0, lead) + tr + part.Substring(lead + trimmed.Length);
        }

        static string Words(string s)
        {
            var w = s.Split(' ');
            bool any = false;
            for (int i = 0; i < w.Length; i++)
            {
                string tr;
                if (w[i].Length > 1 && Lookup(w[i], out tr)) { w[i] = tr; any = true; }
            }
            return any ? string.Join(" ", w) : s;
        }

        static bool Lookup(string es, out string r)
        {
            string[] v;
            if (dict.TryGetValue(es, out v)) { r = Code == "en" ? v[0] : v[1]; return true; }
            r = es; return false;
        }

        // ---------------------------------------------------------------- registro de textos vivos

        sealed class TipEntry
        {
            public ToolTip Tip; public Control Ctl; public Func<string> Text;
            public void Apply() { try { Tip.SetToolTip(Ctl, Text()); } catch (Exception) { } }
        }
        sealed class BindEntry
        {
            public Action<string> Setter; public Func<string> Text;
            public void Apply() { try { Setter(Text()); } catch (Exception) { } }
        }
        static readonly List<TipEntry> tips = new List<TipEntry>();
        static readonly List<BindEntry> binds = new List<BindEntry>();

        /// <summary>Descripción emergente que se re-traduce al cambiar de idioma. tt = null usa una común.</summary>
        public static void Tip(ToolTip tt, Control c, Func<string> text)
        {
            tips.RemoveAll(t => t.Ctl == c && t.Tip == (tt ?? shared));
            var e = new TipEntry { Tip = tt ?? shared, Ctl = c, Text = text };
            tips.Add(e);
            e.Apply();
        }

        /// <summary>Etiqueta (texto en español) que se re-traduce al cambiar de idioma.</summary>
        public static void Bind(Label l, string es) { Bind(s => l.Text = s, () => T(es)); }

        /// <summary>Título de ventana (en español) que se re-traduce al cambiar de idioma.</summary>
        public static void Bind(Form f, string es) { Bind(s => f.Text = s, () => T(es)); }

        public static void Bind(Action<string> setter, Func<string> text)
        {
            var e = new BindEntry { Setter = setter, Text = text };
            binds.Add(e);
            e.Apply();
        }

        // ---------------------------------------------------------------- diccionario: español → { inglés, francés }

        static readonly Dictionary<string, string[]> dict = Build();

        static Dictionary<string, string[]> Build()
        {
            var d = new Dictionary<string, string[]>();
            Action<string, string, string> a = (es, en, fr) => d[es] = new[] { en, fr };
            // ---- palabras y títulos cortos
            a("BANDAS", "BANDS", "BANDES");
            a("INACTIVO", "INACTIVE", "INACTIF");
            a("FILTROS", "FILTERS", "FILTRES");
            a("CONFIGURACIÓN", "SETTINGS", "RÉGLAGES");
            a("SWEEP", "SWEEP", "SWEEP");
            a("WIDE", "WIDE", "WIDE");
            a("PEND. IZQ.", "LEFT SLOPE", "PENTE G.");
            a("PEND. DER.", "RIGHT SLOPE", "PENTE D.");
            a("PEND. P.ALTOS", "HP SLOPE", "PENTE P.-H.");
            a("PEND. P.BAJOS", "LP SLOPE", "PENTE P.-B.");
            a("PASA ALTOS", "HIGH-PASS", "PASSE-HAUT");
            a("PASA BAJOS", "LOW-PASS", "PASSE-BAS");
            a("PASA BANDA", "BAND-PASS", "PASSE-BANDE");
            a("TIPO DE FILTRO", "FILTER TYPE", "TYPE DE FILTRE");
            a("INDEPENDIENTES", "INDEPENDENT", "INDÉPENDANTS");
            a("GANANCIA", "GAIN", "GAIN");
            a("CONTROL DE SUBGRAVES", "SUB-BASS CONTROL", "CONTRÔLE DES SUB-GRAVES");
            a("CONTROL DE GRAVES", "BASS CONTROL", "CONTRÔLE DES GRAVES");
            a("GENERADOR DE SUBGRAVES", "SUB-BASS GENERATOR", "GÉNÉRATEUR DE SUB-GRAVES");
            a("GENERADOR", "GENERATOR", "GÉNÉRATEUR");
            a("ORIGINAL", "ORIGINAL", "ORIGINAL");
            a("DIVISOR", "DIVIDER", "DIVISEUR");
            a("SINTE", "SYNTH", "SYNTHÉ");
            a("PITCH", "PITCH", "PITCH");
            a("AFINACIÓN", "TUNING", "ACCORD");
            a("DETECCIÓN", "DETECTION", "DÉTECTION");
            a("ALINEAR FASE", "ALIGN PHASE", "ALIGNER PHASE");
            a("GRANO", "GRAIN", "GRAIN");
            a("ESTABILIZADOR", "STABILIZER", "STABILISATEUR");
            a("ATAQUE", "ATTACK", "ATTAQUE");
            a("LIBERACIÓN", "RELEASE", "RELÂCHEMENT");
            a("RETENCIÓN", "HOLD", "MAINTIEN");
            a("TECHO", "CEILING", "PLAFOND");
            a("LIMITADOR", "LIMITER", "LIMITEUR");
            a("VOCES", "VOCALS", "VOIX");
            a("PENDIENTE", "SLOPE", "PENTE");
            a("MASTER", "MASTER", "MASTER");
            a("VOLUMEN", "VOLUME", "VOLUME");
            a("AJUSTAR SIN CLIPPING", "FIT WITHOUT CLIPPING", "AJUSTER SANS ÉCRÊTAGE");
            a("RESPUESTA", "RESPONSE", "RÉPONSE");
            a("CURVAS", "CURVES", "COURBES");
            a("VISUALIZADOR", "VISUALIZER", "VISUALISEUR");
            a("ECUALIZADOR", "EQUALIZER", "ÉGALISEUR");
            a("BAJOS PLANOS", "FLAT BASS", "GRAVES À PLAT");
            a("VOZ PLANA", "FLAT VOICE", "VOIX À PLAT");
            a("AGUDOS PLANOS", "FLAT TREBLE", "AIGUS À PLAT");
            a("FRECUENCIA TOPE", "TOP FREQUENCY", "FRÉQ. MAX.");
            a("PENDIENTE MÁX.", "MAX. SLOPE", "PENTE MAX.");
            a("GANANCIA MÁX.", "MAX. GAIN", "GAIN MAX.");
            a("BANDAS DEL ECUALIZADOR", "EQUALIZER BANDS", "BANDES DE L'ÉGALISEUR");
            a("TIPO DE REFUERZO DE CADA BANDA", "BOOST TYPE OF EACH BAND", "TYPE D'ACCENTUATION DE CHAQUE BANDE");
            a("EXACTO", "NARROW", "PRÉCIS");
            a("AMPLIO", "WIDE", "LARGE");
            a("COMPORTAMIENTO DE LOS DESLIZADORES", "SLIDER BEHAVIOR", "COMPORTEMENT DES CURSEURS");
            a("LIGADOS", "LINKED", "LIÉS");
            a("SUBIDA", "RISE", "MONTÉE");
            a("CAÍDA", "FALL", "DESCENTE");
            a("RANGO", "RANGE", "PLAGE");
            a("PICOS", "PEAKS", "CRÊTES");
            a("ACTIVAR EN WINDOWS", "ENABLE IN WINDOWS", "ACTIVER DANS WINDOWS");
            a("DESACTIVAR", "DISABLE", "DÉSACTIVER");
            a("DESCARGAR EQUALIZER APO", "DOWNLOAD EQUALIZER APO", "TÉLÉCHARGER EQUALIZER APO");
            a("Guardar preset", "Save preset", "Enregistrer preset");
            a("Cargar preset", "Load preset", "Charger preset");
            a("Valores de fábrica", "Factory settings", "Réglages d'usine");
            a("TEMAS", "THEMES", "THÈMES");
            a("IDIOMA", "LANGUAGE", "LANGUE");
            a("restaurador de bajos", "bass restorer", "restaurateur de basses");
            a("Bajos", "Bass", "Graves");
            a("Voces", "Vocals", "Voix");
            a("Resultado", "Result", "Résultat");
            a("resultado", "result", "résultat");
            a("Bajos ", "Bass ", "Graves ");
            a("ORIGINAL ", "ORIGINAL ", "ORIGINAL ");
            // ---- ventanas
            a("Limitador — ajustes", "Limiter — settings", "Limiteur — réglages");
            a("Visualizador — ajustes", "Visualizer — settings", "Visualiseur — réglages");
            a("Configuración de ganancia del EQ", "EQ gain settings", "Réglages du gain de l'EQ");
            a("Generador de subgraves — configuración", "Sub-bass generator — settings", "Générateur de sub-graves — réglages");
            a("Voces — configuración", "Vocals — settings", "Voix — réglages");
            a("CONTROL DE SUBGRAVES — configuración", "Sub-bass control — settings", "Contrôle des sub-graves — réglages");
            a("CONTROL DE GRAVES — configuración", "Bass control — settings", "Contrôle des graves — réglages");
            a("Temas", "Themes", "Thèmes");
            // ---- estado y mensajes
            a("✖  Falta Equalizer APO", "✖  Equalizer APO is missing", "✖  Equalizer APO manquant");
            a("Nutʒ DSP se integra en Windows mediante Equalizer APO (gratuito). Instálalo y vuelve a abrir Nutʒ DSP.",
              "Nutʒ DSP plugs into Windows through Equalizer APO (free). Install it and open Nutʒ DSP again.",
              "Nutʒ DSP s'intègre à Windows via Equalizer APO (gratuit). Installez-le puis rouvrez Nutʒ DSP.");
            a("○  Desactivado", "○  Disabled", "○  Désactivé");
            a("Pulsa ACTIVAR EN WINDOWS y todo el audio del sistema pasará por Nutʒ DSP.",
              "Press ENABLE IN WINDOWS and all system audio will go through Nutʒ DSP.",
              "Appuyez sur ACTIVER DANS WINDOWS et tout le son du système passera par Nutʒ DSP.");
            a("Procesando", "Processing", "Traitement");
            a("BYPASS activo: estás escuchando el sonido original.", "BYPASS on: you are hearing the original sound.", "BYPASS actif : vous écoutez le son d'origine.");
            a("Cambios al instante. Puedes cerrar esta ventana: el procesado sigue activo.",
              "Changes apply instantly. You can close this window: processing keeps running.",
              "Changements instantanés. Vous pouvez fermer cette fenêtre : le traitement continue.");
            a("●  Activo  ·  esperando audio", "●  Active  ·  waiting for audio", "●  Actif  ·  en attente d'audio");
            a("Reproduce algo. Si no reacciona, revisa el Configurator de Equalizer APO.",
              "Play something. If nothing happens, check the Equalizer APO Configurator.",
              "Lancez un son. Si rien ne se passe, vérifiez le Configurator d'Equalizer APO.");
            a("Saturador (limitador apagado)", "Saturator (limiter off)", "Saturateur (limiteur coupé)");
            a("Reducción", "Reduction", "Réduction");
            a("Reproduce música unos segundos y vuelve a pulsar AJUSTAR SIN CLIPPING.",
              "Play music for a few seconds and press FIT WITHOUT CLIPPING again.",
              "Lancez de la musique quelques secondes et appuyez de nouveau sur AJUSTER SANS ÉCRÊTAGE.");
            a("Pico antes del master:", "Peak before master:", "Crête avant le master :");
            a("(al mínimo: baja la GANANCIA del bajo)", "(at minimum: lower the bass GAIN)", "(au minimum : baissez le GAIN des basses)");
            a("(al máximo permitido)", "(at the allowed maximum)", "(au maximum autorisé)");
            a("¿Restablecer todos los controles de sonido?", "Reset all sound controls?", "Réinitialiser toutes les commandes du son ?");
            a("No se pudo abrir", "Could not open", "Impossible d'ouvrir");
            a("No se pudo leer el preset:", "Could not read the preset:", "Impossible de lire le preset :");
            a("Nutʒ DSP ya está abierto.", "Nutʒ DSP is already open.", "Nutʒ DSP est déjà ouvert.");
            a("pico", "peak", "crête");
            a("bloques tarde", "late blocks", "blocs en retard");
            // ---- descripciones (tooltips)
            a("Color de esta sección", "Color of this section", "Couleur de cette section");
            a("\nArrastra (Shift = fino) · rueda · clic en el número = escribir · doble clic = por defecto · clic derecho = color",
              "\nDrag (Shift = fine) · wheel · click the number = type it · double-click = default · right-click = color",
              "\nGlisser (Maj = fin) · molette · clic sur le nombre = saisir · double-clic = par défaut · clic droit = couleur");
            a("\nArrastra · rueda · clic en el número = escribir · doble clic = por defecto · clic derecho = color\n(pendiente máxima ajustable en ⚙)",
              "\nDrag · wheel · click the number = type it · double-click = default · right-click = color\n(maximum slope adjustable in ⚙)",
              "\nGlisser · molette · clic sur le nombre = saisir · double-clic = par défaut · clic droit = couleur\n(pente maximale réglable dans ⚙)");
            a("Original: sin generador. La señal original va directa a CONTROL DE GRAVES\n(se activa CONTROL DE GRAVES y se desactiva CONTROL DE SUBGRAVES).",
              "Original: no generator. The original signal goes straight to BASS CONTROL\n(BASS CONTROL turns on and SUB-BASS CONTROL turns off).",
              "Original : sans générateur. Le signal d'origine va directement au CONTRÔLE DES GRAVES\n(le CONTRÔLE DES GRAVES s'active et celui des SUB-GRAVES se désactive).");
            a("Divisor de octava estilo analógico: muy estable, sonido más 'sintético'.",
              "Analog-style octave divider: very stable, more 'synthetic' sound.",
              "Diviseur d'octave de style analogique : très stable, son plus « synthétique ».");
            a("Sintetizador: detecta la nota del bajo y genera una senoidal pura. El sub más limpio y profundo.",
              "Synthesizer: detects the bass note and generates a pure sine. The cleanest and deepest sub.",
              "Synthétiseur : détecte la note de basse et génère une sinusoïde pure. Le sub le plus propre et profond.");
            a("Pitch shift: baja una octava todo el contenido de graves (lo más natural, conserva el timbre).",
              "Pitch shift: lowers all the bass content one octave (most natural, keeps the timbre).",
              "Pitch shift : baisse d'une octave tout le contenu grave (le plus naturel, garde le timbre).");
            a("Afinación del sub: -12 semitonos ±1 (PITCH y SINTE).\nArrastra · rueda · clic en el número = escribir · doble clic = -12 exacto.",
              "Sub tuning: -12 semitones ±1 (PITCH and SYNTH).\nDrag · wheel · click the number = type it · double-click = exactly -12.",
              "Accord du sub : -12 demi-tons ±1 (PITCH et SYNTHÉ).\nGlisser · molette · clic sur le nombre = saisir · double-clic = -12 exact.");
            a("Límite superior de los graves que se analizan para generar el sub.",
              "Upper limit of the bass that is analyzed to generate the sub.",
              "Limite supérieure des graves analysés pour générer le sub.");
            a("Configuración del generador: grano, estabilizador, ataque, liberación y alinear fase",
              "Generator settings: grain, stabilizer, attack, release and phase alignment",
              "Réglages du générateur : grain, stabilisateur, attaque, relâchement et alignement de phase");
            a("Solo PITCH: alinea la onda de cada grano con el anterior para que no se cancelen (elimina el vaivén).",
              "PITCH only: aligns each grain's wave with the previous one so they do not cancel (removes the pumping).",
              "PITCH uniquement : aligne l'onde de chaque grain sur le précédent pour éviter les annulations (supprime le pompage).");
            a("Solo PITCH: duración de cada grano. Más largo = más suave en notas graves; más corto = sigue mejor los golpes.",
              "PITCH only: length of each grain. Longer = smoother on low notes; shorter = follows hits better.",
              "PITCH uniquement : durée de chaque grain. Plus long = plus doux sur les notes graves ; plus court = suit mieux les frappes.");
            a("Mantiene el nivel del sub igual al del bajo original y rellena caídas de volumen.",
              "Keeps the sub level equal to the original bass and fills volume dips.",
              "Maintient le niveau du sub égal à celui de la basse d'origine et comble les creux de volume.");
            a("DIVISOR y SINTE: rapidez con que el sub sigue la entrada de cada golpe.",
              "DIVIDER and SYNTH: how fast the sub follows the onset of each hit.",
              "DIVISEUR et SYNTHÉ : rapidité avec laquelle le sub suit l'attaque de chaque frappe.");
            a("DIVISOR y SINTE: cuánto tarda el sub en desvanecerse tras cada golpe.",
              "DIVIDER and SYNTH: how long the sub takes to fade after each hit.",
              "DIVISEUR et SYNTHÉ : temps que met le sub à s'estomper après chaque frappe.");
            a("Centro del pasa banda: mueve toda la banda ", "Band-pass center: moves the whole band ", "Centre du passe-bande : déplace toute la bande ");
            a("Ancho del pasa banda en Hz.\nEstrecho = concentrado en una zona; ancho = cubre más notas.",
              "Band-pass width in Hz.\nNarrow = focused on one zone; wide = covers more notes.",
              "Largeur du passe-bande en Hz.\nÉtroite = concentrée sur une zone ; large = couvre plus de notes.");
            a("Pendiente del lado izquierdo (graves).", "Slope of the left side (lows).", "Pente du côté gauche (graves).");
            a("Pendiente del lado derecho (agudos).", "Slope of the right side (highs).", "Pente du côté droit (aigus).");
            a("Pasa altos ", "High-pass ", "Passe-haut ");
            a(" (0 = apagado). Llega como máximo hasta el pasa bajos.", " (0 = off). It goes at most up to the low-pass.", " (0 = coupé). Va au plus jusqu'au passe-bas.");
            a("Pasa bajos ", "Low-pass ", "Passe-bas ");
            a(" (desde 20 Hz hasta la frecuencia tope).", " (from 20 Hz up to the top frequency).", " (de 20 Hz jusqu'à la fréquence max.).");
            a("Pasa banda: SWEEP (centro) y WIDE (ancho).", "Band-pass: SWEEP (center) and WIDE (width).", "Passe-bande : SWEEP (centre) et WIDE (largeur).");
            a("Independientes: pasa altos y pasa bajos por separado.", "Independent: separate high-pass and low-pass.", "Indépendants : passe-haut et passe-bas séparés.");
            a("Nivel ", "Level ", "Niveau ");
            a(" (hasta +30 dB).", " (up to +30 dB).", " (jusqu'à +30 dB).");
            a("Centro del pasa banda: mueve toda la banda del sub.", "Band-pass center: moves the whole sub band.", "Centre du passe-bande : déplace toute la bande du sub.");
            a("Centro del pasa banda: mueve toda la banda de los graves.", "Band-pass center: moves the whole bass band.", "Centre du passe-bande : déplace toute la bande des graves.");
            a("Pasa altos del sub (0 = apagado). Llega como máximo hasta el pasa bajos.", "Sub high-pass (0 = off). It goes at most up to the low-pass.", "Passe-haut du sub (0 = coupé). Va au plus jusqu'au passe-bas.");
            a("Pasa altos de los graves (0 = apagado). Llega como máximo hasta el pasa bajos.", "Bass high-pass (0 = off). It goes at most up to the low-pass.", "Passe-haut des graves (0 = coupé). Va au plus jusqu'au passe-bas.");
            a("Pasa bajos del sub (desde 20 Hz hasta la frecuencia tope).", "Sub low-pass (from 20 Hz up to the top frequency).", "Passe-bas du sub (de 20 Hz jusqu'à la fréquence max.).");
            a("Pasa bajos de los graves (desde 20 Hz hasta la frecuencia tope).", "Bass low-pass (from 20 Hz up to the top frequency).", "Passe-bas des graves (de 20 Hz jusqu'à la fréquence max.).");
            a("Nivel del sub (hasta +30 dB).", "Sub level (up to +30 dB).", "Niveau du sub (jusqu'à +30 dB).");
            a("Nivel de los graves (hasta +30 dB).", "Bass level (up to +30 dB).", "Niveau des graves (jusqu'à +30 dB).");
            a("Carga del DSP: parte del tiempo de cada bloque de audio que usa Nutʒ (media · pico).\n", "DSP load: share of each audio block's time used by Nutʒ (average · peak).\n", "Charge du DSP : part du temps de chaque bloc audio utilisée par Nutʒ (moyenne · crête).\n");
            a("Si se acerca al 100 % el audio puede cortarse. 'tarde' = bloques que no llegaron a tiempo.", "Near 100 % the audio may drop out. 'late' = blocks that did not finish in time.", "Près de 100 % le son peut couper. « retard » = blocs non terminés à temps.");
            a("Español", "Spanish", "Espagnol");
            a("Ocultar la barra superior", "Hide the top bar", "Masquer la barre supérieure");
            a("Mostrar la barra superior", "Show the top bar", "Afficher la barre supérieure");
            a("del sub", "of the sub", "du sub");
            a("de los graves", "of the bass", "des graves");
            a("Frecuencia más alta a la que pueden llegar los filtros\n(SWEEP/WIDE o el pasa bajos independiente).",
              "Highest frequency the filters can reach\n(SWEEP/WIDE or the independent low-pass).",
              "Fréquence la plus haute que peuvent atteindre les filtres\n(SWEEP/WIDE ou le passe-bas indépendant).");
            a("Configuración: frecuencia tope y pendiente máxima", "Settings: top frequency and maximum slope", "Réglages : fréquence max. et pente maximale");
            a("Centro del pasa banda (0–", "Band-pass center (0–", "Centre du passe-bande (0–");
            a("Pasa altos de la señal original (0 = apagado).", "High-pass of the original signal (0 = off).", "Passe-haut du signal d'origine (0 = coupé).");
            a("Pasa altos de la señal original (0–", "High-pass of the original signal (0–", "Passe-haut du signal d'origine (0–");
            a(" Hz, 0 = apagado).", " Hz, 0 = off).", " Hz, 0 = coupé).");
            a("Pendiente del pasa altos de voces.", "Slope of the vocals high-pass.", "Pente du passe-haut des voix.");
            a("Frecuencia más alta a la que puede llegar el pasa altos de voces.\nLa perilla PASA ALTOS trabaja de 0 hasta este tope.",
              "Highest frequency the vocals high-pass can reach.\nThe HIGH-PASS knob works from 0 up to this limit.",
              "Fréquence la plus haute que peut atteindre le passe-haut des voix.\nLe bouton PASSE-HAUT va de 0 jusqu'à cette limite.");
            a("Volumen general.", "Overall volume.", "Volume général.");
            a("Ajusta el VOLUMEN al máximo posible sin que los picos (sobre todo del bajo)\nsuperen 0 dBFS, según lo que ha sonado en los últimos 10 segundos.",
              "Sets the VOLUME as high as possible without the peaks (mainly the bass)\ngoing over 0 dBFS, based on the last 10 seconds of audio.",
              "Règle le VOLUME au maximum possible sans que les crêtes (surtout les basses)\ndépassent 0 dBFS, d'après les 10 dernières secondes.");
            a("Encendido: limitador limpio, evita la distorsión.\nApagado: saturador a toda potencia (distorsiona como un amplificador forzado).",
              "On: clean limiter, avoids distortion.\nOff: full-power saturator (distorts like an overdriven amplifier).",
              "Activé : limiteur propre, évite la distorsion.\nCoupé : saturateur à pleine puissance (distord comme un ampli poussé).");
            a("Ajustes del limitador", "Limiter settings", "Réglages du limiteur");
            a("Clipping: se enciende cuando la señal pasa del límite.\n", "Clipping: lights up when the signal goes over the limit.\n", "Écrêtage : s'allume quand le signal dépasse la limite.\n");
            a("Rojo = hay distorsión (limitador apagado: el saturador está recortando).\n", "Red = distortion (limiter off: the saturator is clipping).\n", "Rouge = distorsion (limiteur coupé : le saturateur écrête).\n");
            a("Ámbar = la señal pasa de 0 dBFS pero el limitador encendido la contiene (sin distorsión).\n", "Amber = the signal goes over 0 dBFS but the limiter holds it (no distortion).\n", "Ambre = le signal dépasse 0 dBFS mais le limiteur le retient (sans distorsion).\n");
            a("Usa AJUSTAR SIN CLIPPING para corregirlo.", "Use FIT WITHOUT CLIPPING to fix it.", "Utilisez AJUSTER SANS ÉCRÊTAGE pour le corriger.");
            a("Curvas de respuesta: bajos, voces, EQ y resultado.", "Response curves: bass, vocals, EQ and result.", "Courbes de réponse : graves, voix, EQ et résultat.");
            a("Visualizador de 32 bandas de la música que está sonando, en tiempo real.", "Real-time 32-band visualizer of the music that is playing.", "Visualiseur 32 bandes en temps réel de la musique en cours.");
            a("Movimiento de las barras: subida, caída, rango, ganancia y picos", "Bar motion: rise, fall, range, gain and peaks", "Mouvement des barres : montée, descente, plage, gain et crêtes");
            a("Pone a 0 dB todas las bandas por debajo de 200 Hz.", "Sets every band below 200 Hz to 0 dB.", "Met à 0 dB toutes les bandes sous 200 Hz.");
            a("Pone a 0 dB todas las bandas entre 200 Hz y 2 kHz.", "Sets every band between 200 Hz and 2 kHz to 0 dB.", "Met à 0 dB toutes les bandes entre 200 Hz et 2 kHz.");
            a("Pone a 0 dB todas las bandas por encima de 2 kHz.", "Sets every band above 2 kHz to 0 dB.", "Met à 0 dB toutes les bandes au-dessus de 2 kHz.");
            a("Enciende o apaga el ecualizador de ", "Turns on or off the equalizer of ", "Active ou coupe l'égaliseur de ");
            a(" bandas\n(los valores de las bandas se conservan).", " bands\n(the band values are kept).", " bandes\n(les valeurs des bandes sont conservées).");
            a("Configuración del EQ: número de bandas, ganancia máxima, tipo de refuerzo y deslizadores",
              "EQ settings: number of bands, maximum gain, boost type and sliders",
              "Réglages de l'EQ : nombre de bandes, gain maximal, type d'accentuation et curseurs");
            a("Carga del DSP: parte del tiempo de cada bloque de audio que usa Nutʒ.\n", "DSP load: share of each audio block's time used by Nutʒ.\n", "Charge du DSP : part du temps de chaque bloc audio utilisée par Nutʒ.\n");
            a("Barra = media · marca blanca = pico. Si se acerca al 100 % el audio puede cortarse.", "Bar = average · white mark = peak. Near 100 % the audio may drop out.", "Barre = moyenne · repère blanc = crête. Près de 100 % le son peut couper.");
            a("Nivel máximo de salida. La señal nunca lo supera.", "Maximum output level. The signal never goes over it.", "Niveau de sortie maximal. Le signal ne le dépasse jamais.");
            a("Tiempo en que la ganancia baja suavemente ANTES de cada pico\n(el limitador mira el audio por adelantado: añade este retardo).\nMás largo = más limpio; nunca recorta.",
              "Time over which the gain goes down smoothly BEFORE each peak\n(the limiter looks ahead in the audio: it adds this delay).\nLonger = cleaner; it never clips.",
              "Temps pendant lequel le gain baisse en douceur AVANT chaque crête\n(le limiteur anticipe l'audio : il ajoute ce délai).\nPlus long = plus propre ; n'écrête jamais.");
            a("Rapidez con que se recupera la ganancia tras el pico.\nCorta = más volumen percibido; larga = más natural.",
              "How fast the gain recovers after the peak.\nShort = more perceived loudness; long = more natural.",
              "Rapidité de récupération du gain après la crête.\nCourt = plus de volume perçu ; long = plus naturel.");
            a("Tiempo que se mantiene la reducción antes de liberarla.\nDebe cubrir un ciclo del bajo más grave (40–60 ms) para no distorsionar.",
              "Time the reduction is held before releasing it.\nIt should cover one cycle of the lowest bass (40–60 ms) to avoid distortion.",
              "Durée de maintien de la réduction avant de la relâcher.\nElle doit couvrir un cycle de la basse la plus grave (40–60 ms) pour ne pas distordre.");
            a("\nClic en el número para escribirlo.", "\nClick the number to type it.", "\nCliquez sur le nombre pour le saisir.");
            a("Pendiente más pronunciada que permiten los deslizadores (36 a 100 dB/oct).\nClic en el número para escribirla.",
              "Steepest slope the sliders allow (36 to 100 dB/oct).\nClick the number to type it.",
              "Pente la plus forte permise par les curseurs (36 à 100 dB/oct).\nCliquez sur le nombre pour la saisir.");
            a("\nClic en el número para escribirlo · doble clic = por defecto.", "\nClick the number to type it · double-click = default.", "\nCliquez sur le nombre pour le saisir · double-clic = par défaut.");
            a("Suavizado al subir. 0 = instantánea (lo más fiel a la música).", "Smoothing when rising. 0 = instant (most faithful to the music).", "Lissage à la montée. 0 = instantané (le plus fidèle à la musique).");
            a("Velocidad con que bajan las barras. Más alto = menos amortiguación (más rápido).", "How fast the bars fall. Higher = less damping (faster).", "Vitesse de descente des barres. Plus haut = moins d'amortissement (plus rapide).");
            a("Rango vertical de la escala.", "Vertical range of the scale.", "Plage verticale de l'échelle.");
            a("Sube o baja las barras (solo la vista, no el sonido).", "Moves the bars up or down (display only, not the sound).", "Monte ou descend les barres (affichage seulement, pas le son).");
            a("Marcas de pico sobre cada barra.", "Peak marks over each bar.", "Repères de crête sur chaque barre.");
            a("Visualizador de ", "Visualizer with ", "Visualiseur à ");
            a(" bandas.", " bands.", " bandes.");
            a("Ganancia máxima de los deslizadores del ecualizador (0 a ±100 dB).\n", "Maximum gain of the equalizer sliders (0 to ±100 dB).\n", "Gain maximal des curseurs de l'égaliseur (0 à ±100 dB).\n");
            a("Al reducirla, las bandas que la superen se recortan.\nClic en el número para escribirla · doble clic = ±12 dB.",
              "Lowering it trims the bands that go over it.\nClick the number to type it · double-click = ±12 dB.",
              "En la réduisant, les bandes qui la dépassent sont rabotées.\nCliquez sur le nombre pour le saisir · double-clic = ±12 dB.");
            a("Ecualizador de ", "Equalizer with ", "Égaliseur à ");
            a("Al cambiar, la curva actual se adapta a las nuevas bandas.", "When changed, the current curve is adapted to the new bands.", "En changeant, la courbe actuelle s'adapte aux nouvelles bandes.");
            a("Cada deslizador actúa solo en su frecuencia: picos estrechos y precisos.", "Each slider acts only on its frequency: narrow, precise peaks.", "Chaque curseur agit seulement sur sa fréquence : crêtes étroites et précises.");
            a("Cada deslizador actúa en su frecuencia y en las vecinas (sin llegar a las\nde los siguientes deslizadores): curva más suave.",
              "Each slider acts on its frequency and the neighboring ones (without reaching\nthose of the next sliders): smoother curve.",
              "Chaque curseur agit sur sa fréquence et les voisines (sans atteindre\ncelles des curseurs suivants) : courbe plus douce.");
            a("Cada deslizador se mueve solo.", "Each slider moves on its own.", "Chaque curseur bouge seul.");
            a("Al mover un deslizador, arrastra a sus vecinos (la mitad del movimiento).", "Moving a slider drags its neighbors (half the movement).", "Déplacer un curseur entraîne ses voisins (la moitié du mouvement).");
            a("Temas: colores, modo claro u oscuro y estilo de los controles.", "Themes: colors, light or dark mode and control style.", "Thèmes : couleurs, mode clair ou sombre et style des commandes.");
            a("Idioma de la interfaz", "Interface language", "Langue de l'interface");
            // ---- ventana de temas
            a("PRESETS DE COLOR", "COLOR PRESETS", "PRÉRÉGLAGES DE COULEUR");
            a("MODO", "MODE", "MODE");
            a("OSCURO", "DARK", "SOMBRE");
            a("CLARO", "LIGHT", "CLAIR");
            a("ESTILO DE LOS CONTROLES", "CONTROL STYLE", "STYLE DES COMMANDES");
            a("VIDRIO", "GLASS", "VERRE");
            a("PLANO", "FLAT", "PLAT");
            a("CARICATURA", "CARTOON", "CROQUIS");
            a("METÁLICO", "METALLIC", "MÉTALLIQUE");
            a("Multicolor", "Multicolor", "Multicolore");
            a("Radioactivo", "Radioactive", "Radioactif");
            a("Cherry", "Cherry", "Cerise");
            a("Lavanda", "Lavender", "Lavande");
            a("Océano", "Ocean", "Océan");
            a("Atardecer", "Sunset", "Coucher de soleil");
            a("Bosque", "Forest", "Forêt");
            a("Plata", "Silver", "Argent");
            a("Neón", "Neon", "Néon");
            a("TEMAS · APARIENCIA", "THEMES · APPEARANCE", "THÈMES · APPARENCE");
            a("Tus colores de siempre (los que tenías al actualizar).", "Your usual colors (the ones you had when updating).", "Vos couleurs habituelles (celles que vous aviez lors de la mise à jour).");
            a("Aplica este preset de colores a todas las secciones.", "Applies this color preset to every section.", "Applique ce préréglage de couleurs à toutes les sections.");
            a("Fondo oscuro (el actual).", "Dark background (the current one).", "Fond sombre (l'actuel).");
            a("Fondo claro.", "Light background.", "Fond clair.");
            a("Controles y secciones de cristal (el actual).", "Glass controls and sections (the current one).", "Commandes et sections en verre (l'actuel).");
            a("Controles y secciones clásicos de diseño plano.", "Classic flat-design controls and sections.", "Commandes et sections classiques en design plat.");
            a("Controles y secciones dibujados a lápiz, como un boceto.", "Controls and sections drawn in pencil, like a sketch.", "Commandes et sections dessinées au crayon, comme un croquis.");
            a("Controles y secciones de metal cepillado.", "Brushed-metal controls and sections.", "Commandes et sections en métal brossé.");
            return d;
        }
    }
}
