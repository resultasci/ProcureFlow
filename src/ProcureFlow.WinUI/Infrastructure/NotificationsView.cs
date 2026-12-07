using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Notifications;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Sağ panelde açılan bildirim listesi. Her satırın solunda önem derecesine göre renkli şerit vardır;
/// satıra tıklanınca ilgili ekran ve kayıt açılır.
/// </summary>
public sealed class NotificationsView : XtraUserControl
{
    private readonly GridControl _grid = new() { Dock = DockStyle.Fill };
    private readonly GridView _view;
    private readonly LabelControl _caption = new();

    public NotificationsView()
    {
        _view = new GridView(_grid);
        _grid.MainView = _view;
        _grid.ViewCollection.Add(_view);

        var header = new PanelControl { Dock = DockStyle.Top, Height = 64, BorderStyle = BorderStyles.NoBorder, Padding = new Padding(14, 12, 8, 6) };
        var close = new SimpleButton { Dock = DockStyle.Right, Width = 34, PaintStyle = PaintStyles.Light, ToolTip = "Paneli kapat (Esc)" };
        close.ImageOptions.SvgImage = Icons.Get(Icons.Close);
        close.ImageOptions.SvgImageSize = new Size(16, 16);
        close.Click += (_, _) => CloseRequested?.Invoke();
        _caption.Dock = DockStyle.Fill;
        _caption.AllowHtmlString = true;
        _caption.Appearance.Font = new Font("Segoe UI Semibold", 12.5f);
        header.Controls.Add(_caption);
        header.Controls.Add(close);

        ConfigureView();
        Controls.Add(_grid);
        Controls.Add(header);
    }

    public event Action? CloseRequested;
    public event Action<Notification>? NotificationClicked;

    public void SetItems(IReadOnlyList<Notification> items)
    {
        _caption.Text = items.Count == 0 ? "Bildirimler" : $"Bildirimler  <color=gray><size=-2>{items.Count} kayıt</size></color>";
        _grid.DataSource = items.ToList();
    }

    private void ConfigureView()
    {
        var v = _view;
        v.OptionsBehavior.Editable = false;
        v.OptionsView.ShowGroupPanel = false;
        v.OptionsView.ShowColumnHeaders = false;
        v.OptionsView.ShowIndicator = false;
        v.OptionsView.ShowVerticalLines = DevExpress.Utils.DefaultBoolean.False;
        // Sabit yükseklik: başlık, en fazla iki satır ayrıntı ve ekran adı sığar.
        v.RowHeight = 108;
        v.OptionsSelection.EnableAppearanceFocusedCell = false;
        v.FocusRectStyle = DrawFocusRectStyle.None;
        v.OptionsView.ShowAutoFilterRow = false;
        v.SetEmptyText("Her şey yolunda; bekleyen bildirim yok.");

        var text = v.Columns.AddVisible("Html");
        text.UnboundDataType = typeof(string);
        var html = new DevExpress.XtraEditors.Repository.RepositoryItemHypertextLabel();
        html.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        html.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Top;
        _grid.RepositoryItems.Add(html);
        text.ColumnEdit = html;

        v.CustomUnboundColumnData += (_, e) =>
        {
            if (!e.IsGetData || e.Row is not Notification n) return;
            var date = n.Date is { } d ? $"  ·  {d:dd.MM.yyyy}" : string.Empty;
            e.Value = $"<b>{Escape(n.Title)}</b><br><color=gray>{Escape(n.Detail)}</color><br><size=-1><color=gray>{TargetText(n.Target)}{date}</color></size>";
        };

        // Sol kenarda önem derecesi şeridi.
        v.CustomDrawCell += (_, e) =>
        {
            if (v.GetRow(e.RowHandle) is not Notification n) return;
            e.Appearance.Options.UseTextOptions = true;
            e.DefaultDraw();
            var color = n.Severity switch
            {
                NotificationSeverity.Critical => StatusColors.Red,
                NotificationSeverity.Warning => StatusColors.Orange,
                _ => StatusColors.Blue
            };
            e.Cache.FillRectangle(color, new Rectangle(e.Bounds.X, e.Bounds.Y + 4, 4, e.Bounds.Height - 8));
            e.Handled = true;
        };
        html.Padding = new Padding(14, 8, 8, 8);

        v.RowClick += (_, e) =>
        {
            if (v.GetRow(e.RowHandle) is Notification n) NotificationClicked?.Invoke(n);
        };
        _grid.Cursor = Cursors.Hand;
    }

    private static string TargetText(NotificationTarget target) => target switch
    {
        NotificationTarget.PurchaseRequests => "Satın alma talepleri",
        NotificationTarget.Quotations => "Teklif karşılaştırma",
        NotificationTarget.PurchaseOrders => "Siparişler",
        NotificationTarget.Invoices => "Faturalar",
        NotificationTarget.Products => "Ürünler",
        NotificationTarget.Budgets => "Bütçe yönetimi",
        NotificationTarget.Suppliers => "Tedarikçi performansı",
        _ => string.Empty
    };

    private static string Escape(string text) => text.Replace("<", "‹").Replace(">", "›");
}
