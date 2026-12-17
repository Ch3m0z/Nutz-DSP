using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nutz
{
    public partial class MainForm
    {
        /// <summary>
        /// Sección de bajos completa (CONTROL DE SUBGRAVES o CONTROL DE GRAVES): tipo de filtro
        /// (pasa banda SWEEP/WIDE o pasa altos + pasa bajos independientes), pendientes, ganancia,
        /// ON y ventana ⚙ con frecuencia tope y pendiente máxima. Edita un <see cref="BandParams"/>.
        /// </summary>
        sealed class BandUi
        {
            readonly MainForm f;
            readonly string baseTitle;
            public readonly Section Sec;
            public readonly Knob kSweep, kWide, kHp, kLp, kGain;
            public readonly VSlider vL, vR;
            public readonly NeonButton btnOn, btnCfg, btnBand, btnIndep;
            public readonly Label lblType;
            public readonly TopForm Cfg;
            int type;
            bool active = true;

            public BandUi(MainForm f, string key, string idPrefix, string title, Color accent, string what)
            {
                this.f = f;
                baseTitle = title;
                Sec = f.AddSection(key, title, accent);
                Func<float, string> hz = Hz;
                kSweep = f.AddKnob(Sec, idPrefix + "sweep", "SWEEP", 0, 100, 1, 41, hz, "Centro del pasa banda: mueve toda la banda " + what + ".");
                kWide = f.AddKnob(Sec, idPrefix + "wide", "WIDE", 4, 100, 1, 58, hz, "Ancho del pasa banda en Hz.\nEstrecho = concentrado en una zona; ancho = cubre más notas.");
                vL = f.AddVSlider(Sec, idPrefix + "slopeL", "PEND. IZQ.", "Pendiente del lado izquierdo (graves).");
                vR = f.AddVSlider(Sec, idPrefix + "slopeR", "PEND. DER.", "Pendiente del lado derecho (agudos).");
                kHp = f.AddKnob(Sec, idPrefix + "bhpf", "PASA ALTOS", 0, 70, 1, 12, v => v < 1 ? "OFF" : Hz(v), "Pasa altos " + what + " (0 = apagado). Llega como máximo hasta el pasa bajos.");
                kLp = f.AddKnob(Sec, idPrefix + "blpf", "PASA BAJOS", 20, 100, 1, 70, hz, "Pasa bajos " + what + " (desde 20 Hz hasta la frecuencia tope).");
                kHp.Reverse = true;
                kLp.ValueChanged += (s, e) => UpdateHpRange();
                lblType = new Label { Text = "TIPO DE FILTRO", AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Dim,
                                      Font = Theme.Font(11, true), TextAlign = ContentAlignment.MiddleLeft };
                L.Bind(lblType, "TIPO DE FILTRO");
                btnBand = new NeonButton { Text = "PASA BANDA", Accent = accent, Toggle = true, Checked = true, FontPx = 11 };
                btnIndep = new NeonButton { Text = "INDEPENDIENTES", Accent = accent, Toggle = true, FontPx = 11 };
                btnBand.Click += (s, e) => SetType(DspParams.FilterBandPass);
                btnIndep.Click += (s, e) => SetType(DspParams.FilterIndependent);
                L.Tip(f.tips, btnBand, () => L.T("Pasa banda: SWEEP (centro) y WIDE (ancho)."));
                L.Tip(f.tips, btnIndep, () => L.T("Independientes: pasa altos y pasa bajos por separado."));
                Sec.Controls.AddRange(new Control[] { lblType, btnBand, btnIndep });
                kGain = f.AddKnob(Sec, idPrefix + "gain", "GANANCIA", -15, 30, 0.5f, 0, Db, "Nivel " + what + " (hasta +30 dB).");
                btnOn = new NeonButton { Text = "ON", Accent = accent, Toggle = true, Checked = true, FontPx = 12 };
                btnOn.Click += (s, e) => { btnOn.Text = btnOn.Checked ? "ON" : "OFF"; f.ParamsChanged(); };
                Sec.Controls.Add(btnOn);
                Cfg = new TopForm(title + " — configuración", title + " · CONFIGURACIÓN", DspParams.BassMaxMin, DspParams.BassMaxMax, 100,
                    "Frecuencia más alta a la que pueden llegar los filtros\n(SWEEP/WIDE o el pasa bajos independiente).", accent);
                Cfg.Changed += (s, e) => { ApplyRanges(); f.ParamsChanged(); };
                btnCfg = new NeonButton { Text = "⚙", Accent = accent, FontPx = 15 };
                btnCfg.Click += (s, e) => f.ShowPopup(Cfg);
                L.Tip(f.tips, btnCfg, () => L.T("Configuración: frecuencia tope y pendiente máxima"));
                Sec.Controls.Add(btnCfg);
                UpdateTypeUi();
            }

            void SetType(int t)
            {
                type = t;
                UpdateTypeUi();
                f.ParamsChanged();
            }

            public void UpdateTypeUi()
            {
                bool band = type != DspParams.FilterIndependent;
                btnBand.Checked = band; btnIndep.Checked = !band;
                btnBand.Invalidate(); btnIndep.Invalidate();
                kSweep.Visible = kWide.Visible = band;
                kHp.Visible = kLp.Visible = !band;
                vL.Title = band ? "PEND. IZQ." : "PEND. P.ALTOS";
                vR.Title = band ? "PEND. DER." : "PEND. P.BAJOS";
                vL.Invalidate(); vR.Invalidate();
            }

            /// <summary>El pasa altos independiente nunca pasa del pasa bajos (no se solapan).</summary>
            void UpdateHpRange()
            {
                float hp = kHp.Value;
                kHp.Max = Math.Max(1, kLp.Value - 2);
                kHp.Value = Math.Min(hp, kHp.Max);
                kHp.Invalidate();
            }

            /// <summary>Ajusta los rangos a la frecuencia tope y a la pendiente máxima elegidas.</summary>
            public void ApplyRanges()
            {
                float top = Cfg.Freq.Value, smax = Cfg.Slope.Value;
                float sw = kSweep.Value, wd = kWide.Value, lp = kLp.Value;
                kSweep.Max = top; kWide.Max = top; kLp.Max = top;
                kSweep.Value = Math.Min(sw, top); kWide.Value = Math.Min(wd, top); kLp.Value = Math.Min(lp, top);
                UpdateHpRange();
                foreach (var v in new[] { vL, vR }) { float x = v.Value; v.Max = smax; v.Value = Math.Min(x, smax); v.Invalidate(); }
                kSweep.Invalidate(); kWide.Invalidate(); kLp.Invalidate();
                L.Tip(f.tips, kSweep, () => L.T("Centro del pasa banda (0–") + top.ToString("0") + L.T(" Hz)."));
            }

            /// <summary>Lee los controles y los guarda en b.</summary>
            public void ReadInto(BandParams b)
            {
                b.FilterType = type;
                b.Sweep = kSweep.Value; b.Wide = kWide.Value;
                b.HpFreq = kHp.Value; b.LpFreq = kLp.Value;
                b.HpSlope = vL.Value; b.LpSlope = vR.Value;
                b.GainDb = kGain.Value; b.On = btnOn.Checked;
                b.MaxHz = Cfg.Freq.Value; b.SlopeMax = Cfg.Slope.Value;
            }

            /// <summary>Pone los valores de b en los controles (el llamador desactiva ParamsChanged).</summary>
            public void Apply(BandParams b)
            {
                Cfg.Freq.Value = (float)b.Top;
                Cfg.Slope.Value = b.SlopeMax;
                ApplyRanges();
                type = b.FilterType == DspParams.FilterIndependent ? 1 : 0;
                kLp.Value = b.LpFreq; UpdateHpRange(); kHp.Value = b.HpFreq;
                kSweep.Value = b.Sweep; kWide.Value = b.Wide;
                vL.Value = b.HpSlope; vR.Value = b.LpSlope;
                kGain.Value = b.GainDb;
                btnOn.Checked = b.On; btnOn.Text = b.On ? "ON" : "OFF"; btnOn.Invalidate();
                UpdateTypeUi();
            }

            /// <summary>Actualiza el título con la banda resultante y el estado activo/inactivo.</summary>
            public void UpdateTitle(BandParams b)
            {
                double lo, hi;
                b.Edges(out lo, out hi);
                Sec.Title = baseTitle + "  ·  " + (lo < 1 ? "0" : lo.ToString("0")) + "–" + hi.ToString("0") + " Hz" + (active ? "" : "  ·  INACTIVO");
                Sec.Invalidate(new Rectangle(0, 0, Sec.Width, 36));
            }

            /// <summary>Activa o desactiva la sección (se atenúan sus controles; el selector de color sigue disponible).</summary>
            public void SetActive(bool on)
            {
                active = on;
                foreach (Control c in Sec.Controls)
                    if (!(c is ColorSwatch)) c.Enabled = on;
                Sec.Invalidate();
            }

            public void SetAccent(Color c)
            {
                Cfg.SetAccent(c);
            }

            public void Layout(int w, int h, int knobW, int knobH, int sliderW)
            {
                lblType.SetBounds(14, 38, 110, 24);
                btnBand.SetBounds(124, 38, 104, 24);
                btnIndep.SetBounds(232, 38, 124, 24);
                int bkH = Math.Min(knobH, h - 70);
                Control[] ctl = { kSweep, kWide, vL, vR, kGain };
                int inner = w - 16, pairGap = 6;
                int bk = Math.Min(knobW, (inner - 2 * sliderW - pairGap - 4 * 8) / 3);   // nunca se solapan
                int[] wid = { bk, bk, sliderW, sliderW, bk };
                float space = Math.Max(4, (inner - 3 * bk - 2 * sliderW - pairGap) / 5f);
                float x = 8 + space;
                int y = 64 + (h - 64 - bkH) / 2;
                for (int i = 0; i < 5; i++)
                {
                    ctl[i].SetBounds((int)x, y, wid[i], bkH);
                    x += wid[i] + (i == 2 ? pairGap : space);
                }
                kHp.Bounds = kSweep.Bounds;
                kLp.Bounds = kWide.Bounds;
                btnOn.SetBounds(w - 36 - 66, 5, 60, 28);
                btnCfg.SetBounds(w - 36 - 66 - 34, 5, 28, 28);
            }
        }
    }
}
