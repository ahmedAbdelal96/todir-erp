alter table foundation_finbase.exchange_rate
  drop constraint if exists exchange_rate_purpose_check,
  add constraint exchange_rate_purpose_check
    check (purpose = any (array['Accounting','Commercial','Contractual','BankActual','Settlement','Tax','Reporting']));

alter table foundation_finbase.exchange_rate_source_config
  drop constraint if exists exchange_rate_source_config_purpose_check,
  add constraint exchange_rate_source_config_purpose_check
    check (purpose = any (array['Accounting','Commercial','Contractual','BankActual','Settlement','Tax','Reporting']));
