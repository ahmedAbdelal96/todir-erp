ALTER TABLE business_expenses.expense
    DROP CONSTRAINT IF EXISTS expense_payment_source_check;

ALTER TABLE business_expenses.expense
    ADD CONSTRAINT expense_payment_source_check
    CHECK (payment_source IN ('EmployeePaid', 'CompanyPaid', 'CorporateCard', 'PettyCash', 'Advance'));
