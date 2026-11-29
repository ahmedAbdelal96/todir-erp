import React from "react";
import { useTranslation } from "react-i18next";
import { Surface } from "../../../components/pages/surface.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Checkbox, CheckboxGroup } from "../../../components/primitives/checkbox.tsx";
import { LocalDateField } from "../../../components/fields/local-date-field.tsx";
import type { PlanVersionView } from "../types.ts";

export interface PlanningContextBarProps {
  readonly versions: readonly PlanVersionView[];
  readonly selectedVersionId: string;
  readonly onVersionChange: (versionId: string) => void;
  readonly fromPeriod?: string | undefined;
  readonly onFromPeriodChange?: ((value: string) => void) | undefined;
  readonly toPeriod?: string | undefined;
  readonly onToPeriodChange?: ((value: string) => void) | undefined;
  readonly reportingEntities?: ReadonlyArray<{ readonly id: string; readonly code: string; readonly name: string }> | undefined;
  readonly selectedReportingEntityIds?: string[] | undefined;
  readonly onReportingEntitiesChange?: ((ids: string[]) => void) | undefined;
  readonly extraControls?: React.ReactNode | undefined;
}

export function PlanningContextBar({
  versions,
  selectedVersionId,
  onVersionChange,
  fromPeriod,
  onFromPeriodChange,
  toPeriod,
  onToPeriodChange,
  reportingEntities,
  selectedReportingEntityIds,
  onReportingEntitiesChange,
  extraControls
}: PlanningContextBarProps): React.JSX.Element {
  const { t } = useTranslation("planning");

  const versionOptions = versions.map((v) => ({
    id: v.id,
    label: `${v.name} (${t(`statuses.${v.state}`, v.state)})`
  }));

  return (
    <Surface style={{ padding: "0.875rem 1.25rem", marginBottom: "1rem" }}>
      <div
        style={{
          display: "flex",
          flexWrap: "wrap",
          alignItems: "flex-end",
          gap: "1rem"
        }}
      >
        <div style={{ minWidth: "240px", flex: "1 1 240px", maxWidth: "360px" }}>
        <Select
          label={t("fields.planVersion")}
          selectedKey={selectedVersionId}
          onSelectionChange={(key) => {
            if (key) onVersionChange(String(key));
          }}
          options={versionOptions}
        />
      </div>

      {onFromPeriodChange !== undefined ? (
        <div style={{ minWidth: "160px" }}>
          <LocalDateField
            label={t("fields.startPeriod")}
            value={fromPeriod ?? ""}
            onChange={onFromPeriodChange}
          />
        </div>
      ) : null}

      {onToPeriodChange !== undefined ? (
        <div style={{ minWidth: "160px" }}>
          <LocalDateField
            label={t("fields.endPeriod")}
            value={toPeriod ?? ""}
            onChange={onToPeriodChange}
          />
        </div>
      ) : null}

      {reportingEntities && reportingEntities.length > 1 && onReportingEntitiesChange && selectedReportingEntityIds ? (
        <div data-testid="planning-reporting-entities" style={{ minWidth: "260px", flex: "1 1 260px" }}>
          <CheckboxGroup
            label={t("fields.reportingEntities")}
            description={t("help.overview.reportingEntities")}
            value={selectedReportingEntityIds}
            onChange={onReportingEntitiesChange}
          >
            {reportingEntities.map((entity) => (
              <Checkbox key={entity.id} value={entity.id} label={`${entity.code} — ${entity.name}`} />
            ))}
          </CheckboxGroup>
        </div>
      ) : null}

      {extraControls ? (
        <div style={{ display: "flex", alignItems: "flex-end", gap: "0.5rem", flexWrap: "wrap", marginInlineStart: "auto" }}>
          {extraControls}
        </div>
      ) : null}
      </div>
    </Surface>
  );
}
