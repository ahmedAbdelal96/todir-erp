-- Retain supplier actuals while releasing the remaining PO commitment on owner closure.
alter table business_projects.project_commitment
  drop constraint if exists project_commitment_state_check;

alter table business_projects.project_commitment
  add constraint project_commitment_state_check
  check (state in ('Open','PartiallyActualized','Actualized','Cancelled','Closed'));
