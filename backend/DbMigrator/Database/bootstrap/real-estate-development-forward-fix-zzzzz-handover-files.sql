ALTER TABLE business_real_estate.handover_event
    DROP CONSTRAINT handover_event_event_kind_check,
    ADD COLUMN file_ref uuid,
    ADD COLUMN file_sha256 text,
    ADD CONSTRAINT handover_event_event_kind_check CHECK(event_kind IN
        ('AppointmentScheduled','AppointmentCancelled','KeysDelivered','KeysReturned','ClearanceRecorded',
         'DefectReported','InspectionDeclined','ReadinessEvidence','SignedHandoverEvidence','NoShow')),
    ADD CONSTRAINT handover_event_file_check CHECK(
        (file_ref IS NULL AND file_sha256 IS NULL AND event_kind NOT IN ('ReadinessEvidence','SignedHandoverEvidence'))
        OR (file_ref IS NOT NULL AND file_sha256 IS NOT NULL AND length(file_sha256)=64));
