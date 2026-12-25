using ServNova.SharedKernel;

namespace ServNova.Modules.Notifications.Domain;

#pragma warning disable CA1707
/// <summary>TypeNotification (dictionary, initial list).</summary>
public enum NotificationType
{
    NouvelleDemande, NouvelleProposition, PropositionRetenue, PropositionNonRetenue, CommandeRecue, CommandeAcceptee,
    FondsReserves, PrestationTerminee, PrestationConfirmee, LitigeOuvert, LitigeDecide, NouveauMessage, ProfilVerifie,
    CommandeRefusee, CommandeExpiree, ConditionsValidees, ConditionsRefusees, PrestationDemarree, PrestationRevoquee,
    PaiementAttendu, PaiementDeclare, PaiementConfirme, PaiementNonRecu, CommissionDue, CommissionReglee, MandatApprouve, MandatRefuse,
    PrelevementEchoue, RepriseProposee, EvaluationRecue, LivraisonDisponible, LivraisonPriseEnCharge, LivraisonRamassee, LivraisonConfirmee,
    LivraisonExpiree, LivraisonAnnulee, DevisRecu, DevisAccepte, DevisRefuse,
}

/// <summary>Canal (dictionary).</summary>
public enum NotificationChannel { Push, Email, InApp }

/// <summary>StatutEnvoi (dictionary): delivery of the push or e-mail copy.</summary>
public enum DeliveryStatus { EnAttente, Envoye, Echec }
#pragma warning restore CA1707

/// <summary>
/// Notification (dictionary). The text is rendered in the recipient's language when created (<see cref="TemplateKey"/>
/// keeps the translation key). Only its recipient reads it; reading is the only change.
/// </summary>
public sealed class Notification : Entity
{
    public const int MaxContentLength = 500;
    public const int MaxTemplateKeyLength = 60;

    private Notification()
    {
    }

    public Notification(
        TimeProvider clock, Guid recipientId, NotificationType type, string templateKey, string content,
        NotificationChannel channel = NotificationChannel.InApp, Guid? prestationId = null, Guid? requestId = null)
        : base(clock)
    {
        content = (content ?? string.Empty).Trim();
        if (content.Length is 0 or > MaxContentLength)
            throw new ArgumentException("A notification has a text of 1 to 500 characters.", nameof(content));
        if (string.IsNullOrWhiteSpace(templateKey) || templateKey.Length > MaxTemplateKeyLength)
            throw new ArgumentException("A notification has a template key of 60 characters at most.", nameof(templateKey));
        RecipientId = recipientId;
        Type = type;
        TemplateKey = templateKey;
        Content = content;
        Channel = channel;
        PrestationId = prestationId;
        RequestId = requestId;
        Status = channel == NotificationChannel.InApp ? DeliveryStatus.Envoye : DeliveryStatus.EnAttente;
    }

    public Guid RecipientId { get; private set; }

    public NotificationType Type { get; private set; }

    public string TemplateKey { get; private set; } = null!;

    public string Content { get; private set; } = null!;

    public NotificationChannel Channel { get; private set; }

    public Guid? PrestationId { get; private set; }

    public Guid? RequestId { get; private set; }

    public bool Read { get; private set; }

    public DeliveryStatus Status { get; private set; }

    public void MarkRead(TimeProvider clock)
    {
        if (Read)
            return;
        Read = true;
        Touch(clock);
    }
}
