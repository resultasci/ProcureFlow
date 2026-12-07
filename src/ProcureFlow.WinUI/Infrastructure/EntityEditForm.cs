using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraLayout;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Tek bir kaydı ekleme/düzenleme penceresinin generic soyut atası. Alt sınıflar yalnızca
/// <see cref="BuildEditors"/> içinde alanları tanımlar; veri bağlama, kaydetme ve hata gösterimi buradadır.
/// </summary>
public abstract class EntityEditForm<T> : XtraForm where T : BaseEntity
{
    private readonly Func<T, Task> _save;
    private readonly SimpleButton _saveButton = new() { Text = "Kaydet" };
    private readonly LabelControl _errorSummary;
    private readonly DevExpress.XtraEditors.DXErrorProvider.DXErrorProvider _errors;

    protected EntityEditForm(T entity, string title, Func<T, Task> save, int width = 520, int height = 420)
    {
        Entity = entity;
        _save = save;

        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(width, height);

        Layout = new LayoutControl { Dock = DockStyle.Fill };
        Controls.Add(Layout);

        // Doğrulama hataları mesaj kutusu yerine formun üstünde ve ilgili alanın yanında gösterilir.
        _errorSummary = new LabelControl
        {
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            AllowHtmlString = true,
            Padding = new Padding(14, 10, 14, 4),
            Visible = false
        };
        _errorSummary.Appearance.BindForeColor(() => StatusColors.Red);
        _errorSummary.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        Controls.Add(_errorSummary);
        _errors = new DevExpress.XtraEditors.DXErrorProvider.DXErrorProvider(this);

        // Genişlik baştan verilir; aksi halde sağa sabitlenen butonlar panel genişleyince pencere dışına kayar.
        var buttons = new PanelControl { Dock = DockStyle.Bottom, Width = width, Height = 52, BorderStyle = BorderStyles.NoBorder };
        var cancel = new SimpleButton { Text = "Vazgeç", DialogResult = DialogResult.Cancel, Size = new Size(100, 32) };
        _saveButton.Size = new Size(110, 32);
        _saveButton.ImageOptions.SvgImage = Icons.Get(Icons.Approve);
        _saveButton.ImageOptions.SvgImageSize = new Size(16, 16);
        cancel.Location = new Point(width - 112, 10);
        _saveButton.Location = new Point(width - 230, 10);
        cancel.Anchor = _saveButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        buttons.Controls.AddRange(new Control[] { _saveButton, cancel });
        Controls.Add(buttons);
        Layout.BringToFront();

        AcceptButton = _saveButton;
        CancelButton = cancel;
        _saveButton.Click += async (_, _) => await SaveAsync();
    }

    protected T Entity { get; }
    protected new LayoutControl Layout { get; }

    protected abstract void BuildEditors();

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Layout.BeginUpdate();
        BuildEditors();
        Layout.Root.AddItem(new EmptySpaceItem());
        Layout.EndUpdate();
    }

    private async Task SaveAsync()
    {
        // Odaktaki editörün değerini kaynağa yaz.
        Validate();
        ClearErrors();
        _saveButton.Enabled = false;
        UseWaitCursor = true;
        try
        {
            await BeforeSaveAsync();
            await _save(Entity);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (ProcureFlow.Business.Common.ValidationException ex)
        {
            ShowErrors(ex.Errors);
        }
        catch (Exception ex)
        {
            Messages.ShowError(this, ex);
        }
        finally
        {
            UseWaitCursor = false;
            _saveButton.Enabled = true;
        }
    }

    /// <summary>
    /// Doğrulama hatalarını formun üstünde listeler ve mesajı alan adıyla başlayan editörün yanına
    /// kırmızı uyarı simgesi koyar (ör. "Vergi numarası boş bırakılamaz." → Vergi Numarası alanı).
    /// </summary>
    private void ShowErrors(IReadOnlyList<string> errors)
    {
        var culture = new System.Globalization.CultureInfo("tr-TR");
        BaseEdit? first = null;
        foreach (var item in Layout.Root.Items.OfType<LayoutControlItem>())
        {
            if (item.Control is not BaseEdit editor || string.IsNullOrWhiteSpace(item.Text)) continue;
            // "Tahmini birim fiyat (₺)" gibi başlıklardaki birim kısmı eşleştirmede yok sayılır.
            var caption = System.Text.RegularExpressions.Regex.Replace(item.Text, @"\s*\(.*?\)", string.Empty).Trim().TrimEnd(':');
            var message = errors.FirstOrDefault(e => e.StartsWith(caption + " ", true, culture));
            if (message is null) continue;
            _errors.SetError(editor, message, DevExpress.XtraEditors.DXErrorProvider.ErrorType.Critical);
            first ??= editor;
        }

        _errorSummary.Text = "<b>Kaydedilemedi, lütfen şunları düzeltin:</b><br>" +
                             string.Join("<br>", errors.Select(e => "•  " + e.Replace("<", "‹").Replace(">", "›")));
        _errorSummary.Visible = true;
        first?.Focus();
    }

    private void ClearErrors()
    {
        _errors.ClearErrors();
        _errorSummary.Visible = false;
    }

    /// <summary>Bağlı olmayan alanları (ör. parola) varlığa aktarmak için kanca.</summary>
    protected virtual Task BeforeSaveAsync() => Task.CompletedTask;

    // ------------------------------------------------------------- editör yardımcıları

    protected LayoutControlItem AddItem(string caption, Control editor, int height = 0)
    {
        var item = Layout.Root.AddItem(caption, editor);
        if (height > 0)
        {
            item.SizeConstraintsType = SizeConstraintsType.Custom;
            item.MinSize = new Size(100, height);
            item.MaxSize = new Size(0, height);
        }
        return item;
    }

    private void Bind(BaseEdit editor, string property)
        => editor.DataBindings.Add(nameof(BaseEdit.EditValue), Entity, property, true, DataSourceUpdateMode.OnPropertyChanged);

    protected TextEdit AddText(string caption, string property, int maxLength = 0, string? prompt = null)
    {
        var edit = new TextEdit();
        edit.Properties.MaxLength = maxLength;
        edit.Properties.NullValuePrompt = prompt ?? string.Empty;
        Bind(edit, property);
        AddItem(caption, edit);
        return edit;
    }

    protected MemoEdit AddMemo(string caption, string property, int maxLength = 0, int height = 70)
    {
        var edit = new MemoEdit();
        edit.Properties.MaxLength = maxLength;
        Bind(edit, property);
        AddItem(caption, edit, height);
        return edit;
    }

    protected SpinEdit AddNumber(string caption, string property, decimal min = 0, decimal max = 999_999_999, int decimals = 2, decimal increment = 1)
    {
        var edit = new SpinEdit();
        edit.Properties.MinValue = min;
        edit.Properties.MaxValue = max;
        edit.Properties.Increment = increment;
        edit.Properties.IsFloatValue = decimals > 0;
        edit.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        edit.Properties.DisplayFormat.FormatString = "n" + decimals;
        edit.Properties.EditFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        edit.Properties.EditFormat.FormatString = "n" + decimals;
        Bind(edit, property);
        AddItem(caption, edit);
        return edit;
    }

    protected DateEdit AddDate(string caption, string property)
    {
        var edit = new DateEdit();
        Bind(edit, property);
        AddItem(caption, edit);
        return edit;
    }

    protected CheckEdit AddCheck(string caption, string property)
    {
        var edit = new CheckEdit { Text = caption };
        Bind(edit, property);
        var item = AddItem(caption, edit);
        item.TextVisible = false;
        return edit;
    }

    protected LookUpEdit AddLookup(string caption, string property, object dataSource, string valueMember, string displayMember)
    {
        var edit = new LookUpEdit();
        edit.Properties.DataSource = dataSource;
        edit.Properties.ValueMember = valueMember;
        edit.Properties.DisplayMember = displayMember;
        edit.Properties.Columns.Add(new LookUpColumnInfo(displayMember));
        edit.Properties.ShowHeader = false;
        edit.Properties.ShowFooter = false;
        edit.Properties.NullText = "Seçiniz...";
        edit.Properties.SearchMode = SearchMode.AutoFilter;
        Bind(edit, property);
        AddItem(caption, edit);
        return edit;
    }

    protected LookUpEdit AddEnum<TEnum>(string caption, string property) where TEnum : struct, Enum
        => AddLookup(caption, property, EnumTexts.Items<TEnum>(), nameof(EnumItem.Value), nameof(EnumItem.Text));
}
