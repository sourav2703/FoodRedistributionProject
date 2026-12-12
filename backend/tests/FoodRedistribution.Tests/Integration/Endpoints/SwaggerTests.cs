using System.Net;
using System.Text.Json;
using FluentAssertions;

namespace FoodRedistribution.Tests.Integration.Endpoints;

[Collection(ApiCollection.Name)]
public class SwaggerTests
{
    private readonly ApiFactory _factory;

    public SwaggerTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SwaggerJson_Returns200_WithBearerSchemeAndMultipartRegistration()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        var paths = root.GetProperty("paths");
        paths.TryGetProperty("/api/admin/analytics", out _).Should().BeTrue();
        paths.TryGetProperty("/api/admin/audit-logs", out _).Should().BeTrue();

        paths.TryGetProperty("/api/auth/register", out var registerPath)
            .Should().BeTrue();

        var requestBody = registerPath.GetProperty("post").GetProperty("requestBody");
        requestBody.GetProperty("content").TryGetProperty("multipart/form-data", out _)
            .Should().BeTrue();

        var securityScheme = root.GetProperty("components")
            .GetProperty("securitySchemes")
            .GetProperty("Bearer");

        securityScheme.GetProperty("type").GetString().Should().Be("http");
        securityScheme.GetProperty("scheme").GetString().Should().Be("bearer");
        securityScheme.GetProperty("bearerFormat").GetString().Should().Be("JWT");
    }
}
