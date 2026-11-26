using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BHMS_Backend.Web.Infrastructure.OpenApi;

/// <summary>
/// Adds the Bearer security scheme to the OpenAPI document when Identity Bearer authentication
/// is configured, enabling the Scalar UI to send <c>Authorization: Bearer &lt;token&gt;</c>
/// headers from the interactive documentation.
/// </summary>
internal sealed class BearerSecuritySchemeTransformer(
    IAuthenticationSchemeProvider authenticationSchemeProvider
) : IOpenApiDocumentTransformer
{
    public async Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        var authenticationSchemes = await authenticationSchemeProvider.GetAllSchemesAsync();
        if (
            authenticationSchemes.Any(authScheme =>
                authScheme.Name == IdentityConstants.BearerScheme
            )
        )
        {
            var requirements = new Dictionary<string, IOpenApiSecurityScheme>
            {
                [OpenApiSecurityNames.Bearer] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = OpenApiSecurityNames.BearerHttpScheme,
                    In = ParameterLocation.Header,
                    Description =
                        "Enter the accessToken returned by login, without the Bearer prefix.",
                },
            };
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??=
                new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[OpenApiSecurityNames.Bearer] = requirements[
                OpenApiSecurityNames.Bearer
            ];
        }
    }
}
