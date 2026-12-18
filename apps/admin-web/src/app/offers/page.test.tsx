import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import type { ApiClient, OfferToReview } from "@/lib/api/client";
import { ApiError } from "@/lib/api/errors";
import { SessionProvider } from "@/lib/session";
import OffersReviewPage from "./page";

vi.mock("next/navigation", () => ({ useRouter: () => ({ replace: vi.fn() }) }));
vi.mock("next/link", () => ({
  default: ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href}>{children}</a>,
}));

const entry: OfferToReview = {
  offer: {
    id: "o1", title: "Plomberie partout au Congo", description: "Dépannage rapide", categoryName: "Plomberie",
    type: "Service", modality: "ADomicile", pricingMode: "Fixe", price: { amount: 15000, currency: "XAF" }, items: [],
  },
  provider: { id: "p1", businessName: "Plombier Express", level: "N2", city: "Brazzaville" },
};

function setup(permissions = ["offers.review"], list: OfferToReview[] = [entry]) {
  const client = {
    me: vi.fn().mockResolvedValue({ user: { displayName: "Admin" }, permissions }),
    listOffersToReview: vi.fn().mockResolvedValueOnce({ items: list }).mockResolvedValue({ items: [] }),
    approveOffer: vi.fn().mockResolvedValue(undefined),
    rejectOffer: vi.fn().mockResolvedValue(undefined),
  };
  render(
    <SessionProvider client={client as unknown as ApiClient} initialAuthenticated>
      <OffersReviewPage />
    </SessionProvider>,
  );
  return client;
}

describe("offers review page", () => {
  it("lists the offer with its provider and approves it", async () => {
    const user = userEvent.setup();
    const client = setup();
    expect(await screen.findByText("Plomberie partout au Congo")).toBeInTheDocument();
    expect(screen.getByText(/Plombier Express \(N2\)/)).toBeInTheDocument();
    expect(screen.getByText(/15\s000\sFCFA/)).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Valider et publier" }));

    expect(client.approveOffer).toHaveBeenCalledWith("o1");
    expect(await screen.findByRole("status")).toHaveTextContent("« Plomberie partout au Congo » est publiée.");
    expect(await screen.findByText("Aucune offre en attente de validation.")).toBeInTheDocument();
  });

  it("requires a reason to reject and sends it trimmed", async () => {
    const user = userEvent.setup();
    const client = setup();
    await screen.findByText("Plomberie partout au Congo");

    await user.click(screen.getByRole("button", { name: "Refuser" }));
    await user.click(screen.getByRole("button", { name: "Refuser" }));
    expect(screen.getByRole("alert")).toHaveTextContent("Indiquez le motif du refus.");
    expect(client.rejectOffer).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText("Motif du refus"), "  Photos absentes ");
    await user.click(screen.getByRole("button", { name: "Refuser" }));
    expect(client.rejectOffer).toHaveBeenCalledWith("o1", "Photos absentes");
  });

  it("explains a stale offer instead of a generic error", async () => {
    const user = userEvent.setup();
    const client = setup();
    client.approveOffer.mockRejectedValueOnce(new ApiError(409, "INVALID_TRANSITION"));
    await screen.findByText("Plomberie partout au Congo");

    await user.click(screen.getByRole("button", { name: "Valider et publier" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("n'est plus en attente de vérification");
  });

  it("shows nothing to an admin without offers.review", async () => {
    const client = setup(["categories.manage"]);
    expect(await screen.findByRole("alert")).toHaveTextContent("Vous n'avez pas la permission");
    await waitFor(() => expect(client.listOffersToReview).not.toHaveBeenCalled());
  });
});
