import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactElement } from "react";
import { describe, expect, it, vi } from "vitest";
import type { AdminUser, AdminVerification, ApiClient, Dispute, JournalLine, Parameter } from "@/lib/api/client";
import { ApiError } from "@/lib/api/errors";
import { SessionProvider } from "@/lib/session";
import DisputesPage from "./disputes/page";
import JournalPage from "./journal/page";
import HomePage from "./page";
import ParametersPage from "./parameters/page";
import PrestationsPage from "./prestations/page";
import UsersPage from "./users/page";
import VerificationsPage from "./verifications/page";

vi.mock("next/navigation", () => ({ useRouter: () => ({ replace: vi.fn() }) }));
vi.mock("next/link", () => ({
  default: ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href}>{children}</a>,
}));

const ALL = [
  "users.manage", "permissions.manage", "profiles.verify", "offers.review", "categories.manage", "locations.manage",
  "disputes.resolve", "payments.supervise", "prestations.supervise", "journal.read", "settings.manage",
];

function mount<M extends Record<string, unknown>>(page: ReactElement, methods: M, permissions = ALL) {
  const client = { me: vi.fn().mockResolvedValue({ user: { displayName: "Admin Démo" }, permissions }), ...methods };
  render(
    <SessionProvider client={client as unknown as ApiClient} initialAuthenticated>
      {page}
    </SessionProvider>,
  );
  return client;
}

describe("dashboard", () => {
  it("shows the menu of the admin's permissions and the counts", async () => {
    mount(<HomePage />, {
      listVerifications: vi.fn().mockResolvedValue({ items: [{}, {}] }),
      listOffersToReview: vi.fn().mockResolvedValue({ items: [{}], nextCursor: "x" }),
      listDisputes: vi.fn().mockResolvedValue({ items: [] }),
      listPrestations: vi.fn().mockResolvedValue({ items: [{}] }),
    }, ["profiles.verify", "offers.review", "disputes.resolve", "prestations.supervise"]);
    expect(await screen.findByText("2 vérification(s) à traiter")).toBeInTheDocument();
    expect(await screen.findByText(/offre\(s\) à valider/)).toHaveTextContent("1 ou plus");
    const menu = screen.getByRole("navigation");
    expect(within(menu).getByRole("link", { name: "Litiges" })).toBeInTheDocument();
    expect(within(menu).queryByRole("link", { name: "Utilisateurs" })).not.toBeInTheDocument();
  });

  it("tells an admin without permission to ask for one", async () => {
    mount(<HomePage />, {}, []);
    expect(await screen.findByText(/aucune permission d'administration/)).toBeInTheDocument();
  });
});

const verification: AdminVerification = {
  id: "v1", providerId: "p1", businessName: "Plombier Express", level: "N2", type: "Identite", status: "EnAttente",
  fileId: "f1", requestedAt: "2026-12-20T08:00:00Z",
};

describe("verifications", () => {
  it("approves a pending request", async () => {
    const user = userEvent.setup();
    const client = mount(<VerificationsPage />, {
      listVerifications: vi.fn().mockResolvedValueOnce({ items: [verification] }).mockResolvedValue({ items: [] }),
      approveVerification: vi.fn().mockResolvedValue({ ...verification, status: "Validee" }),
    });
    expect(await screen.findByText("Plombier Express")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /Valider/ }));
    expect(client.approveVerification).toHaveBeenCalledWith("v1");
    expect(await screen.findByRole("status")).toBeInTheDocument();
  });

  it("requires a reason to reject", async () => {
    const user = userEvent.setup();
    const client = mount(<VerificationsPage />, {
      listVerifications: vi.fn().mockResolvedValue({ items: [verification] }),
      rejectVerification: vi.fn().mockResolvedValue({ ...verification, status: "Rejetee" }),
    });
    await screen.findByText("Plombier Express");
    await user.click(screen.getByRole("button", { name: "Refuser" }));
    await user.click(screen.getByRole("button", { name: "Refuser" }));
    expect(screen.getByRole("alert")).toBeInTheDocument();
    expect(client.rejectVerification).not.toHaveBeenCalled();
  });
});

const account: AdminUser = {
  user: { id: "u1", phone: "+242060000002", email: null, displayName: "Client Démo", createdAt: "2026-12-01T10:00:00Z" },
  status: "Actif", capacities: ["Client"], permissions: [],
};

describe("users", () => {
  it("suspends with a reason and shows the server error on the last manager", async () => {
    const user = userEvent.setup();
    const client = mount(<UsersPage />, {
      listUsers: vi.fn().mockResolvedValue({ items: [account] }),
      suspendUser: vi.fn().mockResolvedValue(undefined),
      setPermissions: vi.fn().mockRejectedValue(new ApiError(409, "LAST_PERMISSION_MANAGER")),
    });
    expect(await screen.findByText("Client Démo")).toBeInTheDocument();
    expect(screen.getByText("Client")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Suspendre" }));
    await user.type(screen.getByLabelText("Motif de la suspension"), "  fraude  ");
    await user.click(screen.getByRole("button", { name: "Suspendre" }));
    expect(client.suspendUser).toHaveBeenCalledWith("u1", "fraude");
    expect(await screen.findByRole("status")).toHaveTextContent("Le compte de Client Démo est suspendu.");

    await user.click(screen.getByRole("button", { name: "Modifier les permissions" }));
    await user.click(screen.getByLabelText("Litiges"));
    await user.click(screen.getByRole("button", { name: "Enregistrer" }));
    expect(client.setPermissions).toHaveBeenCalledWith("u1", ["disputes.resolve"]);
    expect(await screen.findByRole("alert")).toBeInTheDocument();
  });

  it("hides the permission editor without permissions.manage", async () => {
    mount(<UsersPage />, { listUsers: vi.fn().mockResolvedValue({ items: [account] }) }, ["users.manage"]);
    await screen.findByText("Client Démo");
    expect(screen.queryByRole("button", { name: "Modifier les permissions" })).not.toBeInTheDocument();
  });
});

const dispute: Dispute = {
  id: "d1", prestationId: "p1", prestationReference: "SN-2026-000004", prestationTitle: "Réparation chauffe-eau",
  reason: "NonConforme", description: "Fuite toujours présente", status: "Ouvert", openedBy: "client",
  clientName: "Client Démo", providerName: "Plombier Express", handledByMe: false, openedAt: "2026-12-20T09:00:00Z",
  evidence: [{ id: "e1", author: "client", fileName: "fuite.jpg", fileUrl: "/api/v1/files/f1/content?sig=x", createdAt: "2026-12-20T09:05:00Z" }],
};

describe("disputes", () => {
  it("takes a dispute, shows its evidence and decides", async () => {
    const user = userEvent.setup();
    const taken = { ...dispute, status: "EnTraitement" as const, handledByMe: true };
    const client = mount(<DisputesPage />, {
      listDisputes: vi.fn().mockResolvedValue({ items: [dispute] }),
      getDispute: vi.fn().mockResolvedValue(dispute),
      takeDispute: vi.fn().mockResolvedValue({ ...taken, evidence: [] }),
      decideDispute: vi.fn().mockResolvedValue({ ...taken, status: "Resolu", decision: "ClasseSansSuite", decisionReason: "Conforme", evidence: [] }),
      absolute: (path: string) => `http://api.test${path}`,
    });
    expect(await screen.findByText("Réparation chauffe-eau")).toBeInTheDocument();
    expect(screen.getByText("Client : Client Démo · Prestataire : Plombier Express")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Voir le détail" }));
    expect(await screen.findByRole("link", { name: "Ouvrir fuite.jpg" })).toHaveAttribute("href", "http://api.test/api/v1/files/f1/content?sig=x");

    await user.click(screen.getByRole("button", { name: "Prendre en charge" }));
    expect(client.takeDispute).toHaveBeenCalledWith("d1");
    expect(await screen.findByText("Vous traitez ce litige.")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ouvrir fuite.jpg" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Rendre la décision" }));
    expect(screen.getByRole("alert")).toHaveTextContent("Indiquez le motif de la décision.");
    await user.type(screen.getByLabelText("Motif de la décision"), "Conforme");
    await user.click(screen.getByRole("button", { name: "Rendre la décision" }));
    expect(client.decideDispute).toHaveBeenCalledWith("d1", "ClasseSansSuite", "Conforme");
    expect(await screen.findByText(/Décision enregistrée/)).toBeInTheDocument();
  });

  it("reads the parties' messages only on request, oldest first, and never once decided", async () => {
    const user = userEvent.setup();
    const getMessages = vi.fn()
      .mockResolvedValueOnce({ messages: [{ id: "m2", author: "provider", text: "Je repasse demain", sentAt: "2026-12-20T08:10:00Z" }], nextCursor: "c1" })
      .mockResolvedValueOnce({ messages: [{ id: "m1", author: "client", text: "Le joint fuit", sentAt: "2026-12-20T08:00:00Z" }], nextCursor: null });
    const decided = { ...dispute, id: "d2", prestationTitle: "Pose de carrelage", status: "Resolu" as const };
    mount(<DisputesPage />, {
      listDisputes: vi.fn().mockResolvedValue({ items: [dispute, decided] }),
      getDispute: vi.fn().mockImplementation((id: string) => Promise.resolve(id === "d2" ? decided : dispute)),
      getMessages,
      absolute: (path: string) => path,
    });
    await user.click((await screen.findAllByRole("button", { name: "Voir le détail" }))[0]);
    await user.click(screen.getByRole("button", { name: "Voir le détail" }));
    // One button only: the decided dispute does not offer it.
    const read = await screen.findByRole("button", { name: "Lire leurs messages" });
    expect(getMessages).not.toHaveBeenCalled();
    await user.click(read);
    expect(await screen.findByText("Je repasse demain")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Messages plus anciens" }));
    const first = await screen.findByText("Le joint fuit");
    expect(getMessages).toHaveBeenLastCalledWith("p1", "c1");
    expect(first.compareDocumentPosition(screen.getByText("Je repasse demain")) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });
});

const line: JournalLine = {
  id: "j1", actorId: "a1", actorName: "Admin Démo", action: "users.suspend", objectType: "user", objectId: "0193aaaa-bbbb",
  occurredAt: "2026-12-20T10:00:00Z", details: { reason: "fraude" },
};

describe("journal", () => {
  it("lists lines, filters by action and loads the next page", async () => {
    const user = userEvent.setup();
    const journal = vi.fn()
      .mockResolvedValueOnce({ items: [line], nextCursor: "c1" })
      .mockResolvedValueOnce({ items: [{ ...line, id: "j2", actorId: null, actorName: null, action: "commissions.collect" }] })
      .mockResolvedValue({ items: [] });
    mount(<JournalPage />, { journal });
    expect(await screen.findByText("users.suspend")).toBeInTheDocument();
    expect(screen.getByText('{"reason":"fraude"}')).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Afficher la suite" }));
    expect(await screen.findByText("Système")).toBeInTheDocument();
    expect(journal).toHaveBeenLastCalledWith({}, "c1");

    await user.type(screen.getByLabelText("Action"), "disputes.");
    await user.click(screen.getByRole("button", { name: "Filtrer" }));
    await waitFor(() => expect(journal).toHaveBeenLastCalledWith(expect.objectContaining({ action: "disputes." }), undefined));
    expect(await screen.findByText("Aucune ligne ne correspond.")).toBeInTheDocument();
  });
});

const parameter: Parameter = {
  key: "commission_rate_pct", value: "5", unit: "%", description: "Taux de commission", modifiedAt: "2026-12-01T00:00:00Z",
};

describe("parameters", () => {
  it("edits a value", async () => {
    const user = userEvent.setup();
    const client = mount(<ParametersPage />, {
      listParameters: vi.fn().mockResolvedValue([parameter]),
      updateParameter: vi.fn().mockResolvedValue({ ...parameter, value: "6" }),
    });
    expect(await screen.findByText("Taux de commission")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Modifier" }));
    const input = screen.getByLabelText("Nouvelle valeur");
    await user.clear(input);
    await user.type(input, "6");
    await user.click(screen.getByRole("button", { name: "Enregistrer" }));
    expect(client.updateParameter).toHaveBeenCalledWith("commission_rate_pct", "6");
    expect(await screen.findByRole("status")).toHaveTextContent("« commission_rate_pct » vaut maintenant 6 %.");
  });

  it("is refused without settings.manage", async () => {
    mount(<ParametersPage />, { listParameters: vi.fn() }, ["journal.read"]);
    await waitFor(() => expect(screen.queryByText("Taux de commission")).not.toBeInTheDocument());
    expect(await screen.findByRole("alert")).toBeInTheDocument();
  });
});

describe("prestations", () => {
  it("opens a prestation with its terms, payments and readable history", async () => {
    const user = userEvent.setup();
    const money = { amount: 15000, currency: "XAF" };
    mount(<PrestationsPage />, {
      listPrestations: vi.fn().mockResolvedValue({ items: [{
        id: "p1", reference: "SN-2026-000001", origin: "Offre", title: "Réparation de fuite d'eau", status: "Validee",
        clientName: "Client Démo", providerName: "Démo Plomberie", total: money, createdAt: "2026-12-20T03:13:00Z", updatedAt: "2026-12-20T03:19:00Z",
      }] }),
      getPrestation: vi.fn().mockResolvedValue({ id: "p1", reference: "SN-2026-000001", title: "x", status: "Validee", terms: { description: "Remplacement du joint.", price: money, quote: { lines: [{ designation: "Joint", quantity: 2, unitPrice: { amount: 1500, currency: "XAF" }, total: { amount: 3000, currency: "XAF" } }], total: { amount: 3000, currency: "XAF" } } },
        supplementaryQuotes: [{ id: "q1", reason: "Tuyau percé", status: "Accepte", lines: [], total: { amount: 7000, currency: "XAF" } }] }),
      prestationHistory: vi.fn().mockResolvedValue([
        { from: null, to: "EnAttente", actor: "client", at: "2026-12-20T03:13:00Z" },
        { from: "Contestee", to: "Validee", actor: "admin", reason: "Classé sans suite", at: "2026-12-20T03:19:00Z" },
      ]),
      prestationPayments: vi.fn().mockResolvedValue([{ id: "pay1", nature: "FraisLivraison", amount: money, status: "Declare" }]),
    });
    await user.click(await screen.findByRole("button", { name: "Voir le détail" }));
    expect(await screen.findByText("Remplacement du joint.")).toBeInTheDocument();
    expect(screen.getByText(/Frais de livraison · 15\s000\sFCFA · Déclaré/)).toBeInTheDocument();
    expect(screen.getByText(/Joint · 2 × 1\s500\sFCFA/)).toBeInTheDocument();
    expect(screen.getByText(/7\s000\sFCFA · Accepté — Tuyau percé/)).toBeInTheDocument();
    expect(screen.getByText(/— → Commande en attente · client/)).toBeInTheDocument();
    expect(screen.getByText(/Contestée → Validée · administrateur/)).toBeInTheDocument();
  });
});
