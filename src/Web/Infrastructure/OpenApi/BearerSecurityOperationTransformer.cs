using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace BHMS_Backend.Web.Infrastructure.OpenApi;

internal sealed class BearerSecurityOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (
            metadata.Any(item => item is IAuthorizeData)
            && !metadata.Any(item => item is IAllowAnonymous)
        )
        {
            operation.Security ??= [];
            operation.Security.Add(
                new OpenApiSecurityRequirement
                {
                    [
                        new OpenApiSecuritySchemeReference(
                            OpenApiSecurityNames.Bearer,
                            context.Document
                        )
                    ] = [],
                }
            );
        }

        return Task.CompletedTask;
    }
}
