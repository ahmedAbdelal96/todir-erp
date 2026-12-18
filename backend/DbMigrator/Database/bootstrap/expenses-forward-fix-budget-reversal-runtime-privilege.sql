-- The reversal intent is an operational recovery record, not an append-only audit fact.
-- Grant only the retry-state updates required by the Expenses owner workflow after
-- the runtime privilege cleanup and after the table-creation migration has run.
grant update on business_expenses.expense_budget_reversal_intent to erp_app;
