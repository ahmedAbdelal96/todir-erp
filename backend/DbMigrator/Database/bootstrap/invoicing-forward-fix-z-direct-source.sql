-- An explicit direct source contract is distinct from a legacy null source.
-- Legacy null-source invoices remain UnknownLegacyOrigin; only an owner-issued
-- source reference with SourceModule=direct may be classified ConfirmedDirect.
alter table business_invoicing.invoice
  drop constraint if exists ck_invoice_source_module_allowed,
  drop constraint if exists invoice_source_module_check;

alter table business_invoicing.invoice
  add constraint ck_invoice_source_module_allowed
    check (source_module is null or source_module in ('direct','sales','purchasing','pos','projects','service')),
  add constraint invoice_source_module_check
    check (source_module is null or source_module in ('direct','sales','purchasing','pos','projects','service'));
