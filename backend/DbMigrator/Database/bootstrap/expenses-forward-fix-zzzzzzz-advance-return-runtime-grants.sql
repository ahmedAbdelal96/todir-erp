-- The return-payment table is introduced after the broad runtime grants pass.
-- Keep its least-privilege owner operations available after every Expenses fix.
grant select, insert, update on business_expenses.business_advance_return_payment to erp_app;
