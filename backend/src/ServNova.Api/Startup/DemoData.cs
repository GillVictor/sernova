using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Features.Admin;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.Modules.Catalog.Domain;
using ServNova.Modules.Matching.Domain;
using ServNova.Persistence;
using ServNova.Platform;
using ServNova.SharedKernel;

namespace ServNova.Api.Startup;

/// <summary>A demonstration account: the password is a public demo value, never a secret (development only).</summary>
public sealed record DemoAccount(string Role, string Phone, string Password, string DisplayName);

/// <summary>
/// Demonstration data for development (D74): an administrator, a provider with three published offers (one sale, deliverable by ServNova),
/// Mobile Money and free slots, a client and a courier (lot 7), all with a verified phone. Replayable: an account or an
/// offer that exists is left as it is, and free slots are added only when none is left in the future.
/// Refused in Production by <see cref="Commands"/>.
/// </summary>
public sealed class DemoDataSeeder(ServNovaDbContext db, TimeProvider clock, PasswordHasher hasher, PermissionService permissions)
{
    public static readonly DemoAccount Admin = new("Administrateur", "+242060000003", "Admin-Demo-2026!", "Admin Démo");
    public static readonly DemoAccount Provider = new("Prestataire", "+242060000001", "Marly-Demo-2026!", "Prestataire Démo");
    public static readonly DemoAccount Client = new("Client", "+242060000002", "Client-Demo-2026!", "Client Démo");
    public static readonly DemoAccount Courier = new("Livreur", "+242060000004", "Livreur-Demo-2026!", "Livreur Démo");

    // Cameroon (D92): a provider of Douala paid by Orange Money, and a client who sees that country only.
    public static readonly DemoAccount CameroonProvider = new("Prestataire (Cameroun)", "+237690000001", "Marly-Demo-2026!", "Prestataire Douala");
    public static readonly DemoAccount CameroonClient = new("Client (Cameroun)", "+237690000002", "Client-Demo-2026!", "Client Douala");

    public static IReadOnlyList<DemoAccount> Accounts { get; } = [Admin, Provider, Client, Courier, CameroonProvider, CameroonClient];

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var country = await db.Countries.SingleOrDefaultAsync(c => c.Code == "CG", cancellationToken)
            ?? throw new InvalidOperationException("Reference data is missing: run db:seed first.");

        var admin = await AccountAsync(Admin, country, cancellationToken);
        var provider = await AccountAsync(Provider, country, cancellationToken);
        var client = await AccountAsync(Client, country, cancellationToken);
        var courier = await AccountAsync(Courier, country, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        var all = await db.Permissions.Select(p => p.Code).ToListAsync(cancellationToken);
        await permissions.ReplaceAsync(null, admin.Id, all, "demo", cancellationToken);

        await ProviderAsync(provider.Id, country, cancellationToken);
        await CameroonAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await RequestAsync(client.Id, country, cancellationToken);
        await CourierAsync(courier.Id, country, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Guid> PlaceAsync(Country country, string city, string? district, CancellationToken cancellationToken) =>
        await db.Locations.Where(l => l.CountryId == country.Id && l.City == city && l.District == district).Select(l => l.Id).SingleAsync(cancellationToken);

    /// <summary>D92: one provider in Akwa (Douala) who works around his quarter, and a client.</summary>
    private async Task CameroonAsync(CancellationToken cancellationToken)
    {
        var country = await db.Countries.SingleAsync(c => c.Code == "CM", cancellationToken);
        var provider = await AccountAsync(CameroonProvider, country, cancellationToken);
        await AccountAsync(CameroonClient, country, cancellationToken);
        if (!await db.ProviderProfiles.AnyAsync(p => p.Id == provider.Id, cancellationToken))
        {
            var akwa = await PlaceAsync(country, "Douala", "Akwa", cancellationToken);
            var profile = new ProviderProfile(clock, provider.Id, "Démo Électricité Akwa", akwa, CoverageMode.Quartier, radiusKm: null);
            profile.SetMobileMoney(clock, MobileMoneyOperator.Orange, "+237690000041");
            db.ProviderProfiles.Add(profile);
            db.ProviderServices.Add(new ProviderService(provider.Id, await LeafAsync("Électricité", cancellationToken), clock.GetUtcNow()));
        }

        await OfferAsync(provider.Id, await LeafAsync("Électricité", cancellationToken), "Dépannage électrique à domicile",
            "Recherche de panne, remplacement de disjoncteur, de prise ou d'interrupteur. Akwa et quartiers voisins.", PricingMode.Fixe, 10_000, cancellationToken);
    }

    /// <summary>Lot 7 (D78): a courier based in Brazzaville who takes the deliveries of the whole city.</summary>
    private async Task CourierAsync(Guid courierId, Country country, CancellationToken cancellationToken)
    {
        if (await db.CourierProfiles.AnyAsync(p => p.Id == courierId, cancellationToken))
            return;
        var brazzaville = await PlaceAsync(country, "Brazzaville", null, cancellationToken);
        db.CourierProfiles.Add(new CourierProfile(clock, courierId, brazzaville, CoverageMode.Ville, radiusKm: null));
    }

    /// <summary>Voie B (D77): an open request of the demo client, in the demo provider's feed.</summary>
    private async Task RequestAsync(Guid clientId, Country country, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (await db.Requests.AnyAsync(r => r.ClientId == clientId && r.Status == RequestStatus.Ouverte && r.ExpiresAt > now, cancellationToken))
            return;
        var place = await PlaceAsync(country, "Brazzaville", "Moungali", cancellationToken);
        var hours = int.Parse(await db.Parameters.Where(p => p.Key == ParameterKeys.RequestDurationHours).Select(p => p.Value).SingleAsync(cancellationToken),
            CultureInfo.InvariantCulture);
        var cap = int.Parse(await db.Parameters.Where(p => p.Key == ParameterKeys.MaxProposalsPerRequest).Select(p => p.Value).SingleAsync(cancellationToken),
            CultureInfo.InvariantCulture);
        db.Requests.Add(new ServiceRequest(clock, clientId, await LeafAsync("Plomberie", cancellationToken), place, "Chauffe-eau qui ne chauffe plus",
            "Le chauffe-eau électrique de la salle de bain ne chauffe plus depuis deux jours. Le disjoncteur ne saute pas.",
            deadline: null, budget: 25_000, currency: "XAF", now + TimeSpan.FromHours(hours), cap, recipientCount: 1, place: RequestPlace.EnPresentiel));
    }

    private async Task<User> AccountAsync(DemoAccount account, Country country, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == account.Phone, cancellationToken);
        if (user is not null)
            return user;
        user = new User(clock, account.Phone, account.DisplayName, "fr", country.Id, hasher.Hash(account.Password), email: null);
        user.VerifyPhone(clock);
        db.Users.Add(user);
        return user;
    }

    private async Task ProviderAsync(Guid providerId, Country country, CancellationToken cancellationToken)
    {
        var potoPoto = await PlaceAsync(country, "Brazzaville", "Poto-Poto", cancellationToken); // where its articles are collected
        var profile = await db.ProviderProfiles.SingleOrDefaultAsync(p => p.Id == providerId, cancellationToken);
        if (profile is null)
        {
            profile = new ProviderProfile(clock, providerId, "Démo Plomberie", potoPoto, CoverageMode.Ville, radiusKm: null);
            // A number of the simulated operator that is always accepted (ends neither with 98 nor 99).
            profile.SetMobileMoney(clock, MobileMoneyOperator.MTN, "+242061234541");
            db.ProviderProfiles.Add(profile);
        }

        var plumbing = await LeafAsync("Plomberie", cancellationToken);
        var electricity = await LeafAsync("Électricité", cancellationToken);
        var fleaMarket = await LeafAsync("Vide-grenier", cancellationToken);
        var services = await db.ProviderServices.Where(s => s.ProviderId == providerId).Select(s => s.CategoryId).ToListAsync(cancellationToken);
        foreach (var category in new[] { plumbing, electricity, fleaMarket }.Where(c => !services.Contains(c)))
            db.ProviderServices.Add(new ProviderService(providerId, category, clock.GetUtcNow()));

        await OfferAsync(providerId, plumbing, "Réparation de fuite d'eau",
            "Recherche et réparation d'une fuite (robinet, siphon, raccord). Pièces simples comprises.", PricingMode.Fixe, 15_000, cancellationToken);
        await OfferAsync(providerId, electricity, "Installation de prise ou d'interrupteur",
            "Pose ou remplacement d'une prise, d'un interrupteur ou d'un point lumineux.", PricingMode.Horaire, 5_000, cancellationToken);
        await GoodsAsync(providerId, fleaMarket, cancellationToken);

        var now = clock.GetUtcNow();
        if (!await db.Slots.AnyAsync(s => s.ProviderId == providerId && s.State == SlotState.Libre && s.Start > now, cancellationToken))
        {
            // Brazzaville is UTC+1: 9 h to 12 h and 14 h to 17 h, local time, for the next five days.
            var day = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
            for (var i = 1; i <= 5; i++)
            {
                db.Slots.Add(new Slot(clock, providerId, day.AddDays(i).AddHours(8), day.AddDays(i).AddHours(11)));
                db.Slots.Add(new Slot(clock, providerId, day.AddDays(i).AddHours(13), day.AddDays(i).AddHours(16)));
            }
        }
    }

    /// <summary>A sale with articles (D75): the provider adds the article photos from the app.</summary>
    private async Task GoodsAsync(Guid providerId, Guid categoryId, CancellationToken cancellationToken)
    {
        const string title = "Vaisselle et ustensiles";
        if (await db.Offers.AnyAsync(o => o.ProviderId == providerId && o.Title == title, cancellationToken))
            return;
        var offer = new Offer(clock, providerId, new OfferTerms(categoryId, title,
            "Vaisselle en bon état, vendue à l'unité. Retrait à Poto-Poto ou livraison dans Brazzaville.", OfferType.Bien, Modality.EnLocal,
            PricingMode.Fixe, new Money(300, "XAF"), "XAF", new Money(1_000, "XAF"),
            [HandoverMode.RetraitClient, HandoverMode.LivraisonVendeur, HandoverMode.LivraisonPlateforme]));
        db.OfferItems.Add(offer.AddItem(clock, "Assiette plate", new Money(500, "XAF"), available: true));
        db.OfferItems.Add(offer.AddItem(clock, "Verre à eau", new Money(300, "XAF"), available: true));
        db.OfferItems.Add(offer.AddItem(clock, "Marmite 10 litres", new Money(4_000, "XAF"), available: false));
        offer.Publish(clock, needsReview: false);
        db.Offers.Add(offer);
    }

    private async Task<Guid> LeafAsync(string name, CancellationToken cancellationToken) =>
        await db.Categories.Where(c => c.Name == name && c.ParentId != null).Select(c => c.Id).FirstAsync(cancellationToken);

    private async Task OfferAsync(
        Guid providerId, Guid categoryId, string title, string description, PricingMode pricing, long price, CancellationToken cancellationToken)
    {
        if (await db.Offers.AnyAsync(o => o.ProviderId == providerId && o.Title == title, cancellationToken))
            return;
        var offer = new Offer(clock, providerId, new OfferTerms(categoryId, title, description, OfferType.Service, Modality.ADomicile,
            pricing, new Money(price, "XAF"), "XAF", DeliveryFee: null, HandoverModes: []));
        offer.Publish(clock, needsReview: false);
        db.Offers.Add(offer);
    }
}
