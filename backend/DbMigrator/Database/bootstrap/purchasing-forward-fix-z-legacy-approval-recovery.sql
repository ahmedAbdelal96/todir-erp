-- The recovery is an audited owner command that advances the resource version
-- without changing the pending business state.
alter table business_purchasing.purchase_requisition_command
    drop constraint if exists purchase_requisition_command_command_type_check;

alter table business_purchasing.purchase_requisition_command
    add constraint purchase_requisition_command_command_type_check
    check (command_type in ('Submit', 'Decision:Approved', 'Decision:Rejected', 'RecoverApprovalBinding'));
