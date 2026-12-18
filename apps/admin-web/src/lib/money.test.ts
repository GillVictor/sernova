import { describe, expect, it } from "vitest";
import { formatMoney } from "./money";

describe("formatMoney", () => {
  it("shows XAF without decimals (no minor unit)", () => {
    expect(formatMoney({ amount: 15000, currency: "XAF" }).replace(/\s/g, " ")).toBe("15 000 FCFA");
  });

  it("divides currencies that have cents", () => {
    expect(formatMoney({ amount: 1250, currency: "EUR" }).replace(/\s/g, " ")).toBe("12,50 €");
  });
});
