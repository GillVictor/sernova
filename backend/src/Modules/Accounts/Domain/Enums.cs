namespace ServNova.Modules.Accounts.Domain;

// Values are those of the dictionary ("Enumerations" sheet), as they appear in the API and the database (D41).
#pragma warning disable CA1707 // dictionary values, not C# naming

public enum AccountStatus { Actif, Suspendu }

public enum Capacity { Client, Prestataire, Livreur }

public enum ProfileStatus { Brouillon, Actif, Suspendu }

public enum VerificationLevel { N0, N1, N2, N3 }

public enum CoverageMode { Quartier, Ville, Rayon, Pays }

public enum ActiveLocation { Travail, Domicile }

public enum VerificationType { Telephone, Identite, Activite, Autre }

public enum ValidationState { EnAttente, Validee, Rejetee }

public enum SmsPurpose { Verification, Reinitialisation }

public enum DevicePlatform { Android, iOS, Web }

public enum PaymentMode { Especes, MobileMoney }

public enum MobileMoneyOperator { MTN, Airtel, Orange }
#pragma warning restore CA1707
