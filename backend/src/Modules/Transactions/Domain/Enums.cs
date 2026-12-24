namespace ServNova.Modules.Transactions.Domain;

#pragma warning disable CA1707
/// <summary>StatutPrestation (dictionary; state machine, section 3).</summary>
public enum PrestationStatus { EnAttenteDeValidation, Planifiee, EnCours, Terminee, Validee, Contestee, Revoquee }

/// <summary>OriginePrestation: voie A (an order) or voie B (a proposal).</summary>
public enum PrestationOrigin { Commande, Proposition }

/// <summary>ObjetSuivi: the objects whose statuses are kept in the history.</summary>
public enum TrackedObject { Commande, Prestation, Paiement, Livraison }

/// <summary>TypeJustificatif (dictionary).</summary>
public enum EvidenceType { Livrable, Photo, Document, Lien }

/// <summary>Who acts on a prestation: one of its parties, or the platform (scheduled tasks, an administrator).</summary>
public enum Party { Client, Provider, System, Admin }
#pragma warning restore CA1707
