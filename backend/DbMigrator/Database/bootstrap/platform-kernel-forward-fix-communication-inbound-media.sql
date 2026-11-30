alter table platform.communication_inbound_event add column if not exists media_references jsonb not null default '[]'::jsonb;
