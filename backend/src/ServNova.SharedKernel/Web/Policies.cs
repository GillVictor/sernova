namespace ServNova.SharedKernel.Web;

/// <summary>Names shared by the modules and the API host.</summary>
public static class Policies
{
    /// <summary>Strict per-address rate limit (login, SMS codes, creations), configured by the API host.</summary>
    public const string StrictRateLimit = "strict";

    /// <summary>Base path of every route of the contract.</summary>
    public const string ApiBase = "api/v1";
}
