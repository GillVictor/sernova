using ServNova.SharedKernel;

namespace ServNova.Platform;

/// <summary>ParametrePlateforme (dictionary): a business setting changed without redeploying (S1-T9).</summary>
public sealed class PlatformParameter : Entity
{
    private PlatformParameter()
    {
    }

    public PlatformParameter(TimeProvider clock, string key, string value, string unit, string description)
        : base(clock)
    {
        Key = key;
        Value = value;
        Unit = unit;
        Description = description;
    }

    public string Key { get; private set; } = null!;

    public string Value { get; private set; } = null!;

    public string Unit { get; private set; } = null!;

    public string Description { get; private set; } = null!;

    public void Change(TimeProvider clock, string value)
    {
        Value = value;
        Touch(clock);
    }
}

/// <summary>Keys of the "Paramètres" sheet of the dictionary.</summary>
public static class ParameterKeys
{
    public const string CommissionRate = "tauxCommission";
    public const string Exemptions = "nombreExonerations";
    public const string MaxProviderServices = "maxServicesPrestataire";
    public const string ProviderResponseHours = "delaiReponsePrestataire";
    public const string TermsValidationHours = "delaiValidationConditions";
    public const string DisputeWindowHours = "fenetreContestation";
    public const string ReviewWindowDays = "fenetreEvaluation";
    public const string RequestDurationHours = "dureeDemande";
    public const string MaxProposalsPerRequest = "maxPropositionsParDemande";
    public const string CollectionRetries = "nombreRelances";
    public const string CollectionRetryHours = "intervalleRelance";
    public const string RegularisationDays = "delaiRegularisation";
    public const string HandoverCodeAttempts = "essaisCodeRemise";
    public const string DeliveryWithoutCourierHours = "delaiLivraisonSansPreneur";
    public const string CourierPositionIntervalSeconds = "intervallePositionLivreur";
    public const string CourierPositionRetentionMinutes = "conservationPositionLivreur";
    public const string DeliveryFeePerCity = "fraisLivraisonParVille";
    public const string MaxPendingOrdersPerClient = "maxCommandesEnAttenteParClient";
    public const string MaxOpenRequestsPerClient = "maxDemandesOuvertesParClient";
}
