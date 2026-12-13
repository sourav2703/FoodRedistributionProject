using ClosedXML.Excel;
using FoodRedistribution.Application.DTOs.Admin;

namespace FoodRedistribution.API.Services;

/// <summary>
/// Builds styled, multi-sheet ClosedXML workbooks for the admin analytics and audit screens.
/// Every sheet gets a bold emerald header row, frozen panes and auto-fitted column widths.
/// </summary>
public sealed class ExcelExportService
{
    private const string EmeraldHex = "#059669";

    public byte[] BuildAnalyticsWorkbook(
        AdminAnalyticsDto analytics,
        IReadOnlyList<AdminListingDto> listings)
    {
        using var workbook = new XLWorkbook();

        BuildSummarySheet(workbook.AddWorksheet("Summary KPIs"), analytics);
        BuildCategorySheet(workbook.AddWorksheet("By Food Category"), analytics);
        BuildLifecycleSheet(workbook.AddWorksheet("Listing Lifecycle"), analytics);
        BuildListingsSheet(workbook.AddWorksheet("All Listings"), listings);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public byte[] BuildAuditLogWorkbook(IReadOnlyList<AuditLogDto> logs)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Audit Logs");

        sheet.Cell(1, 1).Value = "Actor Name";
        sheet.Cell(1, 2).Value = "Role";
        sheet.Cell(1, 3).Value = "Action";
        sheet.Cell(1, 4).Value = "Entity";
        sheet.Cell(1, 5).Value = "Summary";
        sheet.Cell(1, 6).Value = "Timestamp (UTC)";

        var row = 2;
        foreach (var log in logs)
        {
            sheet.Cell(row, 1).Value = log.ActorName ?? log.ActorEmail ?? "System / automated";
            sheet.Cell(row, 2).Value = RoleLabel(log.ActorRole);
            sheet.Cell(row, 3).Value = Humanize(log.Action);
            sheet.Cell(row, 4).Value = log.EntityType;
            sheet.Cell(row, 5).Value = log.Summary ?? string.Empty;
            sheet.Cell(row, 6).Value = log.CreatedAtUtc;
            sheet.Cell(row, 6).Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
            row++;
        }

        StyleSheet(sheet, 6);
        return Save(workbook);
    }

    private static void BuildSummarySheet(IXLWorksheet sheet, AdminAnalyticsDto analytics)
    {
        sheet.Cell(1, 1).Value = "Metric";
        sheet.Cell(1, 2).Value = "Value";
        sheet.Cell(1, 3).Value = "Notes";

        var rows = new (string Metric, object Value, string Notes)[]
        {
            ("Total listings", analytics.TotalListings, "All surplus batches ever posted"),
            ("Active listings", analytics.ActiveListings, "Available, partially reserved or reserved"),
            ("Servings posted", analytics.TotalServingsPosted, "Food portions offered by donors"),
            ("Servings rescued", analytics.TotalServingsRescued, "Portions verified as picked up"),
            ("Servings expired", analytics.TotalServingsExpired, "Portions lost to expiry"),
            ("Waste mitigation rate (%)", analytics.WasteMitigationRatePercent, "Rescued / posted servings"),
            ("Stale quality alerts", analytics.StaleQualityFlagsCount, "Stale-food rejections logged"),
            ("Approved donors", analytics.ApprovedDonors, "KYC-approved FoodDonor accounts"),
            ("Approved NGOs", analytics.ApprovedNgos, "KYC-approved VerifiedNGO accounts"),
            ("Pending KYC approvals", analytics.PendingKycCount, "Awaiting admin review"),
            ("Deactivated accounts", analytics.DeactivatedAccountsCount, "Suspended by an administrator"),
            ("Food saved (kg)", analytics.FoodSavedKg, "Estimated rescued food weight"),
            ("CO2 prevented (kg)", analytics.Co2PreventedKg, "Estimated avoided emissions")
        };

        var row = 2;
        foreach (var entry in rows)
        {
            sheet.Cell(row, 1).Value = entry.Metric;
            sheet.Cell(row, 2).Value = entry.Value switch
            {
                int integer => integer,
                double number => number,
                decimal decimalValue => (double)decimalValue,
                _ => entry.Value.ToString() ?? string.Empty
            };
            sheet.Cell(row, 3).Value = entry.Notes;
            row++;
        }

        StyleSheet(sheet, 3);
    }

    private static void BuildCategorySheet(IXLWorksheet sheet, AdminAnalyticsDto analytics)
    {
        sheet.Cell(1, 1).Value = "Category";
        sheet.Cell(1, 2).Value = "Servings Posted";
        sheet.Cell(1, 3).Value = "Servings Rescued";
        sheet.Cell(1, 4).Value = "Servings Expired";
        sheet.Cell(1, 5).Value = "Recovery %";

        var row = 2;
        foreach (var category in analytics.ByCategory)
        {
            var recovery = category.ServingsPosted == 0
                ? 0d
                : Math.Round(category.ServingsRescued * 100d / category.ServingsPosted, 2);

            sheet.Cell(row, 1).Value = Humanize(category.Category.ToString());
            sheet.Cell(row, 2).Value = category.ServingsPosted;
            sheet.Cell(row, 3).Value = category.ServingsRescued;
            sheet.Cell(row, 4).Value = category.ServingsExpired;
            sheet.Cell(row, 5).Value = recovery;
            row++;
        }

        StyleSheet(sheet, 5);
    }

    private static void BuildLifecycleSheet(IXLWorksheet sheet, AdminAnalyticsDto analytics)
    {
        sheet.Cell(1, 1).Value = "Status";
        sheet.Cell(1, 2).Value = "Batch Count";

        var row = 2;
        foreach (var status in analytics.ByListingStatus.OrderBy(entry => entry.Status))
        {
            sheet.Cell(row, 1).Value = Humanize(status.Status.ToString());
            sheet.Cell(row, 2).Value = status.Count;
            row++;
        }

        StyleSheet(sheet, 2);
    }

    private static void BuildListingsSheet(
        IXLWorksheet sheet,
        IReadOnlyList<AdminListingDto> listings)
    {
        var headers = new[]
        {
            "Title", "Donor", "Category", "Status", "Total Servings",
            "Remaining", "Pickup Address", "Created (UTC)", "Expires (UTC)"
        };

        for (var column = 0; column < headers.Length; column++)
        {
            sheet.Cell(1, column + 1).Value = headers[column];
        }

        var row = 2;
        foreach (var listing in listings)
        {
            sheet.Cell(row, 1).Value = listing.Title;
            sheet.Cell(row, 2).Value = listing.DonorName;
            sheet.Cell(row, 3).Value = Humanize(listing.FoodCategory.ToString());
            sheet.Cell(row, 4).Value = Humanize(listing.Status.ToString());
            sheet.Cell(row, 5).Value = listing.TotalServings;
            sheet.Cell(row, 6).Value = listing.RemainingServings;
            sheet.Cell(row, 7).Value = listing.PickupAddress;
            sheet.Cell(row, 8).Value = listing.CreatedAtUtc;
            sheet.Cell(row, 9).Value = listing.ExpiresAtUtc;
            sheet.Cell(row, 8).Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
            sheet.Cell(row, 9).Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
            row++;
        }

        StyleSheet(sheet, headers.Length);
    }

    private static void StyleSheet(IXLWorksheet sheet, int columnCount)
    {
        var header = sheet.Range(1, 1, 1, columnCount);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml(EmeraldHex);
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        header.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        header.Style.Border.BottomBorderColor = XLColor.FromHtml("#047857");

        sheet.Row(1).Height = 20;
        sheet.SheetView.FreezeRows(1);
        sheet.Columns(1, columnCount).AdjustToContents();
    }

    private static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static string Humanize(string value) =>
        string.Concat(value.Select((character, index) =>
            index > 0 && char.IsUpper(character) ? $" {character}" : character.ToString()));

    private static string RoleLabel(string? role) => role switch
    {
        "FoodDonor" => "Food donor",
        "VerifiedNGO" => "Verified NGO",
        "Admin" => "Administrator",
        null or "" => "System",
        _ => role
    };
}
