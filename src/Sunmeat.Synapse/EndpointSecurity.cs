namespace Sunmeat.Synapse;

/// <summary>Endpoint validation shared by provider configuration helpers. Credentials are never placed in endpoints.</summary>
public static class SynapseEndpointPolicy
{
    /// <summary>
    /// Requires an absolute HTTPS base URI without user information, query, or fragment. Plain HTTP is allowed only
    /// for loopback endpoints that the application explicitly configured as local.
    /// </summary>
    public static Uri ValidateBaseUri(Uri endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!endpoint.IsAbsoluteUri || endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
        {
            throw new ArgumentException("Use an absolute base URI without user information, query string, or fragment.", nameof(endpoint));
        }

        if (endpoint.Scheme == Uri.UriSchemeHttps)
        {
            return endpoint;
        }

        if (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback)
        {
            return endpoint;
        }

        throw new ArgumentException("Use HTTPS. Plain HTTP is accepted only for explicitly configured loopback endpoints.", nameof(endpoint));
    }

    /// <summary>Returns true when the endpoint is a loopback HTTP or HTTPS URI.</summary>
    public static bool IsLoopback(Uri endpoint) =>
        endpoint.IsAbsoluteUri && endpoint.IsLoopback && endpoint.Scheme is "http" or "https";
}
