using DevExpress.Images;
using DevExpress.Utils.Svg;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>DevExpress'in hazır SVG ikon kütüphanesinden kullanılan ikonlar.</summary>
public static class Icons
{
    public const string Dashboard = "svgimages/business%20objects/bo_dashboard.svg";
    public const string Supplier = "svgimages/business%20objects/bo_vendor.svg";
    public const string Product = "svgimages/business%20objects/bo_product.svg";
    public const string Category = "svgimages/business%20objects/bo_category.svg";
    public const string Department = "svgimages/business%20objects/bo_department.svg";
    public const string Employee = "svgimages/business%20objects/bo_employee.svg";
    public const string Request = "svgimages/business%20objects/bo_task.svg";
    public const string Quotation = "svgimages/business%20objects/bo_quote.svg";
    public const string Order = "svgimages/business%20objects/bo_order.svg";
    public const string Invoice = "svgimages/business%20objects/bo_invoice.svg";
    public const string User = "svgimages/business%20objects/bo_user.svg";
    public const string Ai = "svgimages/miscellaneous/ai.svg";
    public const string Idea = "svgimages/icon%20builder/business_idea.svg";

    public const string Add = "svgimages/icon%20builder/actions_add.svg";
    public const string Edit = "svgimages/icon%20builder/actions_edit.svg";
    public const string Delete = "svgimages/icon%20builder/actions_trash.svg";
    public const string Refresh = "svgimages/icon%20builder/actions_refresh.svg";
    public const string Approve = "svgimages/icon%20builder/actions_checkcircled.svg";
    public const string Reject = "svgimages/icon%20builder/actions_deletecircled.svg";
    public const string Send = "svgimages/icon%20builder/actions_send.svg";
    public const string Cancel = "svgimages/outlook%20inspired/cancel.svg";
    public const string Copy = "svgimages/edit/copy.svg";
    public const string Excel = "svgimages/export/exporttoxlsx.svg";
    public const string Receive = "svgimages/outlook%20inspired/shipmentreceived.svg";
    public const string Payment = "svgimages/outlook%20inspired/paymentpaid.svg";
    public const string Unpaid = "svgimages/outlook%20inspired/paymentunpaid.svg";
    public const string Warning = "svgimages/business%20objects/bo_attention.svg";
    public const string Key = "svgimages/icon%20builder/security_key.svg";
    public const string Logout = "svgimages/outlook%20inspired/close.svg";
    public const string Skin = "svgimages/business%20objects/bo_appearance.svg";
    public const string Report = "svgimages/business%20objects/bo_report.svg";
    public const string Print = "svgimages/icon%20builder/actions_print.svg";
    public const string Bell = "svgimages/icon%20builder/actions_bell.svg";
    public const string Close = "svgimages/outlook%20inspired/close.svg";
    public const string Sun = "svgimages/icon%20builder/weather_sunny.svg";
    public const string Moon = "svgimages/icon%20builder/weather_moon.svg";
    public const string Money = "svgimages/icon%20builder/business_money.svg";
    public const string Show = "svgimages/xaf/state_itemvisibility_show.svg";
    public const string Hide = "svgimages/xaf/state_itemvisibility_hide.svg";
    public const string History = "svgimages/business%20objects/bo_audit_changehistory.svg";
    public const string Budget = "svgimages/icon%20builder/shopping_wallet.svg";
    public const string Scorecard = "svgimages/business%20objects/bo_kpi_scorecard.svg";
    public const string Question = "svgimages/icon%20builder/actions_question.svg";
    public const string Import = "svgimages/xaf/action_modeldifferences_import.svg";
    public const string Attach = "svgimages/icon%20builder/actions_attach.svg";
    public const string Open = "svgimages/actions/open.svg";
    public const string Save = "svgimages/diagramicons/save.svg";

    public static SvgImage? Get(string key)
    {
        try { return ImageResourceCache.Default.GetSvgImage(key); }
        catch { return null; } // İkon bulunamazsa arayüz ikonsuz devam eder.
    }
}
