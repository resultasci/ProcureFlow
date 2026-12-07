using DevExpress.XtraEditors;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Ekran yerleşimi için küçük yardımcılar.</summary>
public static class LayoutHelpers
{
    /// <summary>
    /// Bölme çizgisini sabit piksel yerine oranla konumlandırır. İlk boyutlandırmada oran uygulanır,
    /// pencere boyutu değiştiğinde oran yeniden uygulanır. Kullanıcı çizgiyi sürükleyebilir.
    /// </summary>
    public static SplitContainerControl UseRatio(this SplitContainerControl split, double ratio)
    {
        int Total() => split.Horizontal ? split.Width : split.Height;
        void Apply()
        {
            if (Total() < 100) return;
            split.SplitterPosition = (int)(Total() * ratio);
        }
        // Boyut olayı sürerken konum değiştirilirse alt pencereler eski yerinde çizilebiliyor; bu yüzden ertelenir.
        void Schedule()
        {
            if (split.IsHandleCreated) split.BeginInvoke(Apply);
            else Apply();
        }
        split.SizeChanged += (_, _) => Schedule();
        split.VisibleChanged += (_, _) => Schedule();
        return split;
    }

    /// <summary>Etiketi kenarlardan boşluklu bir kabın içine alır (otomatik yükseklikli etiketlerde Padding metni keser).</summary>
    public static Control WithMargin(this Control control, Padding margin)
    {
        var host = new PanelControl
        {
            Dock = control.Dock,
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
            Padding = margin
        };
        control.Dock = DockStyle.Top;
        host.Controls.Add(control);
        void Fit() => host.Height = control.Height + margin.Vertical;
        control.SizeChanged += (_, _) => Fit();
        Fit();
        return host;
    }
}
