using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid.Localization;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// DevExpress bileşenlerinin varsayılan İngilizce metinlerini (Find, Clear, Yes/No, menüler...) Türkçeye çevirir.
/// Çevrilmeyen metinler DevExpress'in varsayılanıyla gösterilir.
/// </summary>
public static class TurkishLocalization
{
    public static void Apply()
    {
        Localizer.Active = new EditorsLocalizer();
        GridLocalizer.Active = new GridTurkishLocalizer();
    }

    private sealed class EditorsLocalizer : Localizer
    {
        public override string GetLocalizedString(StringId id) => id switch
        {
            StringId.XtraMessageBoxOkButtonText => "Tamam",
            StringId.XtraMessageBoxCancelButtonText => "Vazgeç",
            StringId.XtraMessageBoxYesButtonText => "Evet",
            StringId.XtraMessageBoxNoButtonText => "Hayır",
            StringId.XtraMessageBoxAbortButtonText => "Durdur",
            StringId.XtraMessageBoxRetryButtonText => "Yeniden Dene",
            StringId.XtraMessageBoxIgnoreButtonText => "Yoksay",
            StringId.OK => "Tamam",
            StringId.Cancel => "Vazgeç",
            StringId.DateEditToday => "Bugün",
            StringId.DateEditClear => "Temizle",
            StringId.TextEditMenuCopy => "Kopyala",
            StringId.TextEditMenuCut => "Kes",
            StringId.TextEditMenuPaste => "Yapıştır",
            StringId.TextEditMenuDelete => "Sil",
            StringId.TextEditMenuSelectAll => "Tümünü Seç",
            StringId.TextEditMenuUndo => "Geri Al",
            StringId.InvalidValueText => "Geçersiz değer",
            StringId.CaptionError => "Hata",
            StringId.CheckChecked => "Seçili",
            StringId.CheckUnchecked => "Seçili değil",
            _ => base.GetLocalizedString(id)
        };
    }

    private sealed class GridTurkishLocalizer : GridLocalizer
    {
        public override string GetLocalizedString(GridStringId id) => id switch
        {
            GridStringId.FindControlFindButton => "Ara",
            GridStringId.FindControlClearButton => "Temizle",
            GridStringId.FindNullPrompt => "Aramak için yazın...",
            GridStringId.GridGroupPanelText => "Gruplamak için bir sütun başlığını buraya sürükleyin",
            GridStringId.MenuColumnSortAscending => "Artan Sırala",
            GridStringId.MenuColumnSortDescending => "Azalan Sırala",
            GridStringId.MenuColumnClearSorting => "Sıralamayı Kaldır",
            GridStringId.MenuColumnGroup => "Bu Sütuna Göre Grupla",
            GridStringId.MenuColumnUnGroup => "Gruplamayı Kaldır",
            GridStringId.MenuColumnColumnCustomization => "Sütun Seçici",
            GridStringId.MenuColumnRemoveColumn => "Sütunu Gizle",
            GridStringId.MenuColumnBestFit => "En Uygun Genişlik",
            GridStringId.MenuColumnBestFitAllColumns => "Tüm Sütunlar İçin En Uygun Genişlik",
            GridStringId.MenuColumnFilterEditor => "Filtre Düzenleyici",
            GridStringId.MenuColumnFindFilterShow => "Arama Panelini Göster",
            GridStringId.MenuColumnFindFilterHide => "Arama Panelini Gizle",
            GridStringId.MenuColumnAutoFilterRowShow => "Filtre Satırını Göster",
            GridStringId.MenuColumnAutoFilterRowHide => "Filtre Satırını Gizle",
            GridStringId.MenuColumnClearFilter => "Filtreyi Temizle",
            GridStringId.MenuGroupPanelShow => "Gruplama Panelini Göster",
            GridStringId.MenuGroupPanelHide => "Gruplama Panelini Gizle",
            GridStringId.MenuGroupPanelFullExpand => "Tümünü Genişlet",
            GridStringId.MenuGroupPanelFullCollapse => "Tümünü Daralt",
            GridStringId.MenuGroupPanelClearGrouping => "Gruplamayı Temizle",
            GridStringId.MenuFooterSum => "Toplam",
            GridStringId.MenuFooterMin => "En Küçük",
            GridStringId.MenuFooterMax => "En Büyük",
            GridStringId.MenuFooterCount => "Adet",
            GridStringId.MenuFooterAverage => "Ortalama",
            GridStringId.MenuFooterNone => "Yok",
            GridStringId.CustomizationCaption => "Sütun Seçici",
            GridStringId.FilterPanelCustomizeButton => "Filtreyi Düzenle",
            GridStringId.PopupFilterAll => "(Tümü)",
            GridStringId.PopupFilterBlanks => "(Boş)",
            GridStringId.PopupFilterNonBlanks => "(Boş olmayan)",
            _ => base.GetLocalizedString(id)
        };
    }
}
