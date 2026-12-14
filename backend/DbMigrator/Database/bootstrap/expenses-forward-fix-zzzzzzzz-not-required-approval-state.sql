alter table business_expenses.expense drop constraint if exists expense_approval_state_check;
alter table business_expenses.expense
    add constraint expense_approval_state_check
    check (approval_state in ('Pending', 'Approved', 'Rejected', 'NotRequired')) not valid;
alter table business_expenses.expense validate constraint expense_approval_state_check;
