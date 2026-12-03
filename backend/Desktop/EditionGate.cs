using Klarix.Api.Hosting;
using Klarix.Api.Localization;
using Klarix.Api.Security;

namespace Klarix.Api.Desktop;

// Endpoints that exist on the server only (the Docker updater, the reverse-proxy view). In the Windows program they answer
// 404 desktop.not_available. Every endpoint is classified: see EndpointClassificationTests.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class ServerOnlyAttribute : Attribute;

// Endpoints that exist in the Windows program only. On the server they answer the plain 404 of an unknown API address.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class DesktopOnlyAttribute : Attribute;

// Passkey (WebAuthn) sign-in and enrolment: available wherever EditionContext.PasskeysAvailable says so.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class RequiresPasskeysAttribute : Attribute;

public static class EditionGate
{
    // Runs after routing (the endpoint is known) and before rate limiting and authentication, so an endpoint of the other
    // edition is simply not there, signed in or not. The controller of such an endpoint is never created.
    public static IApplicationBuilder UseEditionGate(this IApplicationBuilder app, EditionContext edition) =>
        app.Use(async (ctx, next) =>
        {
            var metadata = ctx.GetEndpoint()?.Metadata;
            if (metadata is not null)
            {
                if ((edition.IsDesktop && metadata.GetMetadata<ServerOnlyAttribute>() is not null) ||
                    (!edition.PasskeysAvailable && metadata.GetMetadata<RequiresPasskeysAttribute>() is not null))
                {
                    await ApiError.WriteAsync(ctx, StatusCodes.Status404NotFound, ErrorCodes.DesktopNotAvailable, Messages.Desktop.NotAvailable);
                    return;
                }
                if (!edition.IsDesktop && metadata.GetMetadata<DesktopOnlyAttribute>() is not null)
                {
                    await ApiError.WriteAsync(ctx, StatusCodes.Status404NotFound, ErrorCodes.NotFound, Messages.Request.ApiAddressUnknown);
                    return;
                }
            }
            await next();
        });
}
