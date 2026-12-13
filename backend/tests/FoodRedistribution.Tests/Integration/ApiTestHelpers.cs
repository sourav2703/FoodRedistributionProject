using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace FoodRedistribution.Tests.Integration;

internal static class ApiTestHelpers
{
    public static byte[] ValidPdf(string marker = "kyc") =>
        Encoding.ASCII.GetBytes($"%PDF-1.4\n% {marker}\n1 0 obj\n<<>>\nendobj\n%%EOF");

    public static byte[] InvalidPdf() =>
        Encoding.ASCII.GetBytes("this is definitely not a pdf");

    public static MultipartFormDataContent CreateRegisterForm(
        string email,
        string role,
        bool includeKyc = true,
        byte[]? kycBytes = null,
        string kycFileName = "kyc.pdf",
        bool includeFssai = true,
        bool includeNgoFields = true,
        string password = ApiFactory.DefaultPassword,
        string? fullName = null,
        string? emailOtpCode = null)
    {
        var form = new MultipartFormDataContent($"----boundary-{Guid.NewGuid():N}");

        form.Add(new StringContent(fullName ?? "Test User"), "FullName");
        form.Add(new StringContent(email), "Email");
        form.Add(new StringContent(password), "Password");
        form.Add(new StringContent("9876543210"), "PhoneNumber");
        form.Add(new StringContent(role), "Role");

        if (!string.IsNullOrWhiteSpace(emailOtpCode))
        {
            form.Add(new StringContent(emailOtpCode), "EmailOtpCode");
        }

        if (role == "FoodDonor" && includeFssai)
        {
            form.Add(new StringContent("FSSAI-123456789"), "FssaiLicenseNumber");
        }

        if (role == "VerifiedNGO" && includeNgoFields)
        {
            form.Add(new StringContent("NGO-DARPAN-123"), "NgoRegistrationNumber");
            form.Add(new StringContent("Helping Hands Foundation"), "DistributingAgencyName");
            form.Add(new StringContent("80"), "MaxServingCapacity");
        }

        if (includeKyc)
        {
            AddKycFile(form, kycBytes ?? ValidPdf(), kycFileName);
        }

        return form;
    }

    /// <summary>Requests a registration OTP and returns the captured code from the fake mailer.</summary>
    public static async Task<string> RequestRegisterOtpAsync(ApiFactory factory, string email)
    {
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/request-register-otp",
            new { email });
        response.EnsureSuccessStatusCode();

        return factory.Emails.OtpFor(email)
               ?? throw new InvalidOperationException("Registration OTP was not captured.");
    }

    public static void AddKycFile(
        MultipartFormDataContent form,
        byte[] content,
        string fileName = "kyc.pdf",
        string fieldName = "Documents",
        string contentType = "application/pdf")
    {
        var fileContent = new ByteArrayContent(content);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, fieldName, fileName);
    }

    public static async Task<JsonElement> LoginAsync(
        HttpClient client,
        string email,
        string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    public static string GetString(JsonElement element, string propertyName) =>
        element.GetProperty(propertyName).GetString() ?? string.Empty;

    public static Guid GetGuid(JsonElement element, string propertyName) =>
        element.GetProperty(propertyName).GetGuid();

    public static HttpClient CreateAuthorizedClient(ApiFactory factory, string accessToken)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    public static object BuildListingPayload(
        int totalServings = 50,
        string title = "Surplus lunch",
        string foodCategory = "CookedMeals",
        string storageCondition = "HotPacked",
        double latitude = 22.5867,
        double longitude = 88.4172,
        DateTime? preparedAtUtc = null,
        DateTime? expiresAtUtc = null,
        bool hygieneConfirmed = true)
    {
        var preparedAt = preparedAtUtc ?? DateTime.UtcNow;
        var expiresAt = expiresAtUtc ?? preparedAt.AddHours(4);

        return new
        {
            title,
            description = "Freshly prepared surplus meals for redistribution.",
            foodCategory,
            totalServings,
            storageCondition,
            hygieneConfirmed,
            preparedAtUtc = preparedAt,
            expiresAtUtc = expiresAt,
            pickupAddress = "Salt Lake Sector V, Kolkata",
            latitude,
            longitude
        };
    }

    public static async Task<HttpClient> CreateAuthorizedClientForUserAsync(
        ApiFactory factory,
        string email,
        string password = ApiFactory.DefaultPassword)
    {
        using var tokenClient = factory.CreateClient();
        var login = await LoginAsync(tokenClient, email, password);
        return CreateAuthorizedClient(factory, GetString(login, "accessToken"));
    }
}
