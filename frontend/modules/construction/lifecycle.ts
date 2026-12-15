import type { ConstructionCollection } from "./types.ts";

export type ConstructionAction = "issue" | "award" | "quote" | "link-project" | "agree" | "revise" | "certify" | "dispute" | "correct" | "correct-handover" | "complete" | "terminate" | "close" | "cancel" | "validate" | "apply" | "handoff" | "allocate" | "reconcile-owner";

export function availableActions(collection: ConstructionCollection, state: string): ConstructionAction[] {
  switch (collection) {
    case "sites": return state === "Active" || state === "Draft" ? ["complete", "cancel"] : state === "Completed" ? ["correct-handover"] : [];
    case "estimates": return state === "Draft" ? ["revise", "issue", "cancel"] : state === "Issued" ? ["quote", "award", "cancel"] : state === "Awarded" ? ["link-project"] : [];
    case "contracts": return state === "Draft" ? ["revise", "agree", "cancel"] : state === "Active" ? ["revise", "complete", "terminate", "cancel"] : state === "Completed" || state === "Terminated" ? ["close"] : [];
    case "work-packages": return state === "Active" ? ["complete", "cancel"] : [];
    case "activities": return state === "Recorded" ? ["correct"] : [];
    case "certificates": return state === "Draft" ? ["revise", "certify", "dispute", "cancel"] : state === "Certified" ? ["handoff", "correct"] : state === "Disputed" ? ["correct", "cancel"] : [];
    case "funding": return state === "Recorded" ? ["allocate", "correct"] : [];
    case "opening-batches": return state === "Draft" ? ["revise", "validate", "cancel"] : state === "Validated" ? ["reconcile-owner", "apply", "cancel"] : [];
  }
}
