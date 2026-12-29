import React, { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { usePartyList } from "../../directory/public.ts";
import { projectsApi } from "../../projects/public.ts";
import { Dialog } from "../../../components/primitives/dialog.tsx";
import { Button } from "../../../components/primitives/button.tsx";
import { TextField } from "../../../components/primitives/text-field.tsx";
import { TextArea } from "../../../components/primitives/text-area.tsx";
import { Select } from "../../../components/primitives/select.tsx";
import { Checkbox } from "../../../components/primitives/checkbox.tsx";
import { Alert } from "../../../components/primitives/alert.tsx";
import { useRealEstateMutations } from "../hooks/use-real-estate-queries.ts";
import { useRealEstateErrorMessage } from "./real-estate-badges.tsx";
import type { PropertyLocationDto, PropertyUnitDto } from "../types.ts";
import styles from "../real-estate.module.css";

const UNIT_TYPES = ["Apartment", "Villa", "Commercial", "Plot", "Building", "LandParcel", "Other"] as const;
const PURPOSES = ["Residential", "Commercial", "MixedUse", "Parking", "Storage", "Land", "Other"] as const;
const LOCATION_KINDS = ["Parcel", "Phase", "Building", "Floor", "Zone"] as const;
const RIGHT_KINDS = ["Unit", "Building", "Parking", "Storage", "Bundled", "ExclusiveUse"] as const;

export function CreateDevelopmentDialog({
  entityId,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const { data: parties } = usePartyList({ page: 1, pageSize: 50, status: "Active" });
  const { data: projects } = useQuery({
    queryKey: ["projects", entityId, "lookup"],
    queryFn: () => projectsApi.listProjects(entityId, { page: 1, pageSize: 50 }),
    enabled: isOpen && Boolean(entityId)
  });

  const [projectId, setProjectId] = useState("");
  const [sellerId, setSellerId] = useState("");
  const [code, setCode] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [jurisdictionCode, setJurisdictionCode] = useState("EG");
  const [authorityRef, setAuthorityRef] = useState("");
  const [evidenceRef, setEvidenceRef] = useState("");
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (isOpen) {
      setError(null);
      if (!projectId && projects?.items[0]) setProjectId(projects.items[0].id);
      if (!sellerId && parties?.items[0]) setSellerId(parties.items[0].id);
    }
  }, [isOpen, projects, parties, projectId, sellerId]);

  const handleSubmit = async () => {
    setError(null);
    if (!projectId || !sellerId || !code.trim() || !displayName.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      await mutations.createDevelopment.mutateAsync({
        body: {
          projectId,
          legalSellerPartyId: sellerId,
          developmentCode: code.trim(),
          displayName: displayName.trim(),
          jurisdictionCode: jurisdictionCode.trim() || "EG",
          sellerAuthorityReference: authorityRef.trim() || null,
          authorityEvidenceReference: evidenceRef.trim() || null
        }
      });
      setCode("");
      setDisplayName("");
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.createDevelopment")}
      size="medium"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.createDevelopment.isPending} onPress={handleSubmit}>
            {t("actions.createDevelopment")}
          </Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <div className={styles.grid2}>
          <TextField label={t("fields.developmentCode")} value={code} onChange={setCode} inputDir="ltr" isRequired />
          <TextField label={t("fields.displayName")} value={displayName} onChange={setDisplayName} isRequired />
          <Select
            label={t("fields.project")}
            selectedKey={projectId || null}
            onSelectionChange={k => setProjectId(String(k ?? ""))}
            options={(projects?.items ?? []).map(p => ({ id: p.id, label: `${p.projectNumber} — ${p.name}` }))}
            isRequired
          />
          <Select
            label={t("fields.sellerParty")}
            selectedKey={sellerId || null}
            onSelectionChange={k => setSellerId(String(k ?? ""))}
            options={(parties?.items ?? []).map(p => ({ id: p.id, label: p.displayName }))}
            isRequired
          />
          <TextField label={t("fields.jurisdictionCode")} value={jurisdictionCode} onChange={setJurisdictionCode} inputDir="ltr" />
          <TextField label={t("fields.authorityReference")} value={authorityRef} onChange={setAuthorityRef} inputDir="ltr" />
        </div>
        <TextField label={t("fields.evidenceReference")} value={evidenceRef} onChange={setEvidenceRef} inputDir="ltr" />
      </div>
    </Dialog>
  );
}

export function CreateLocationDialog({
  entityId,
  developmentId,
  locations,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly developmentId: string;
  readonly locations: readonly PropertyLocationDto[];
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const [parentLocationId, setParentLocationId] = useState("");
  const [locationKind, setLocationKind] = useState(locations.length === 0 ? "Parcel" : "Phase");
  const [locationCode, setLocationCode] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (isOpen) {
      setError(null);
      if (locations.length === 0) {
        setLocationKind("Parcel");
        setParentLocationId("");
      }
    }
  }, [isOpen, locations.length]);

  const handleSubmit = async () => {
    setError(null);
    if (!locationCode.trim() || !displayName.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      await mutations.createLocation.mutateAsync({
        developmentId,
        body: {
          developmentId,
          parentLocationId: parentLocationId || null,
          locationKind,
          locationCode: locationCode.trim(),
          displayName: displayName.trim()
        }
      });
      setLocationCode("");
      setDisplayName("");
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.addLocation")}
      size="small"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.createLocation.isPending} onPress={handleSubmit}>{t("actions.save")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <Select
          label={t("fields.locationKind")}
          selectedKey={locationKind}
          onSelectionChange={k => setLocationKind(String(k ?? "Building"))}
          options={LOCATION_KINDS.map(k => ({ id: k, label: t(`enums.locationKind.${k}`) }))}
        />
        <Select
          label={t("fields.parentLocation")}
          selectedKey={parentLocationId || "__none__"}
          onSelectionChange={k => setParentLocationId(k === "__none__" ? "" : String(k ?? ""))}
          options={[{ id: "__none__", label: "—" }, ...locations.map(l => ({ id: l.id, label: `${l.locationCode} — ${l.displayName}` }))]}
        />
        <TextField label={t("fields.locationCode")} value={locationCode} onChange={setLocationCode} inputDir="ltr" isRequired />
        <TextField label={t("fields.displayName")} value={displayName} onChange={setDisplayName} isRequired />
      </div>
    </Dialog>
  );
}

export function CreateUnitDialog({
  entityId,
  developmentId,
  locations,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly developmentId: string;
  readonly locations: readonly PropertyLocationDto[];
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const [unitCode, setUnitCode] = useState("");
  const [unitType, setUnitType] = useState("Apartment");
  const [purpose, setPurpose] = useState("Residential");
  const [locationId, setLocationId] = useState("");
  const [plannedArea, setPlannedArea] = useState("");
  const [areaUnitCode, setAreaUnitCode] = useState("SQM");
  const [deliveryDate, setDeliveryDate] = useState("");
  const [evidenceRef, setEvidenceRef] = useState("");
  const [error, setError] = useState<string | null>(null);

  const allowFloor = unitType !== "Villa" && unitType !== "Plot" && unitType !== "LandParcel";
  const filteredLocations = allowFloor ? locations : locations.filter(l => l.locationKind !== "Floor");

  const handleSubmit = async () => {
    setError(null);
    if (!unitCode.trim() || !evidenceRef.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      const areaNum = plannedArea ? Number(plannedArea) : null;
      await mutations.createPropertyUnit.mutateAsync({
        developmentId,
        body: {
          unitCode: unitCode.trim(),
          unitType,
          purpose,
          locationId: locationId || null,
          plannedArea: areaNum,
          measuredArea: areaNum,
          areaUnitCode: areaUnitCode.trim() || "SQM",
          measurementBasis: "Gross",
          expectedDeliveryDate: deliveryDate || null,
          propertyIdentityEvidenceReference: evidenceRef.trim()
        }
      });
      setUnitCode("");
      setEvidenceRef("");
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.addUnit")}
      size="medium"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.createPropertyUnit.isPending} onPress={handleSubmit}>{t("actions.addUnit")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <div className={styles.grid2}>
          <TextField label={t("fields.unitCode")} value={unitCode} onChange={setUnitCode} inputDir="ltr" isRequired />
          <Select
            label={t("fields.unitType")}
            selectedKey={unitType}
            onSelectionChange={k => setUnitType(String(k ?? "Apartment"))}
            options={UNIT_TYPES.map(u => ({ id: u, label: t(`enums.unitType.${u}`) }))}
          />
          <Select
            label={t("fields.purpose")}
            selectedKey={purpose}
            onSelectionChange={k => setPurpose(String(k ?? "Residential"))}
            options={PURPOSES.map(p => ({ id: p, label: t(`enums.purpose.${p}`) }))}
          />
          <Select
            label={t("fields.location")}
            selectedKey={locationId || "__none__"}
            onSelectionChange={k => setLocationId(k === "__none__" ? "" : String(k ?? ""))}
            options={[{ id: "__none__", label: "—" }, ...filteredLocations.map(l => ({ id: l.id, label: `${l.locationCode} — ${l.displayName}` }))]}
          />
          <TextField label={t("fields.plannedArea")} value={plannedArea} onChange={setPlannedArea} inputDir="ltr" />
          <TextField label={t("fields.areaUnitCode")} value={areaUnitCode} onChange={setAreaUnitCode} inputDir="ltr" />
          <TextField label={t("fields.expectedDeliveryDate")} type="date" value={deliveryDate} onChange={setDeliveryDate} inputDir="ltr" />
          <TextField label={t("fields.evidenceReference")} value={evidenceRef} onChange={setEvidenceRef} inputDir="ltr" isRequired />
        </div>
      </div>
    </Dialog>
  );
}

export function BulkUnitsDialog({
  entityId,
  developmentId,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly developmentId: string;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const [text, setText] = useState("U-101, Apartment, Residential, 125, DEED-101\nU-102, Villa, Residential, 320, DEED-102");
  const [results, setResults] = useState<string[]>([]);
  const [running, setRunning] = useState(false);

  const handleBulk = async () => {
    setRunning(true);
    setResults([]);
    const lines = text.split(/\r?\n/).map(l => l.trim()).filter(Boolean);
    const out: string[] = [];
    for (const line of lines) {
      const [unitCode, unitType = "Apartment", purpose = "Residential", areaStr = "100", evidence = "BULK-REF"] = line.split(",").map(s => s.trim());
      if (!unitCode) continue;
      try {
        await mutations.createPropertyUnit.mutateAsync({
          developmentId,
          body: {
            unitCode,
            unitType,
            purpose,
            plannedArea: Number(areaStr) || null,
            measuredArea: Number(areaStr) || null,
            areaUnitCode: "SQM",
            measurementBasis: "Gross",
            propertyIdentityEvidenceReference: evidence
          }
        });
        out.push(`${unitCode}: OK`);
      } catch (e) {
        out.push(`${unitCode}: ${getErrorMessage(e)}`);
      }
    }
    setResults(out);
    setRunning(false);
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.bulkAddUnits")}
      size="medium"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.close")}</Button>
          <Button variant="primary" isDisabled={running} onPress={handleBulk}>{t("actions.bulkAddUnits")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        <TextArea label={t("fields.bulkUnitsLines")} value={text} onChange={setText} rows={5} />
        {results.length > 0 && (
          <Alert variant="info" title={t("messages.savedSuccess")}>
            {results.join(" | ")}
          </Alert>
        )}
      </div>
    </Dialog>
  );
}

export function ReviseUnitSpecDialog({
  entityId,
  unit,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly unit: PropertyUnitDto;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const [measuredArea, setMeasuredArea] = useState(unit.measuredArea?.toString() ?? "");
  const [specRef, setSpecRef] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async () => {
    setError(null);
    if (!specRef.trim() || !reason.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      await mutations.revisePropertySpecification.mutateAsync({
        developmentId: unit.developmentId,
        unitId: unit.id,
        body: {
          plannedArea: unit.plannedArea,
          measuredArea: measuredArea ? Number(measuredArea) : unit.measuredArea,
          areaUnitCode: unit.areaUnitCode,
          measurementBasis: unit.measurementBasis,
          expectedDeliveryDate: unit.expectedDeliveryDate,
          specificationReference: specRef.trim(),
          reason: reason.trim(),
          expectedVersion: unit.version
        }
      });
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.reviseSpec")}
      size="small"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.revisePropertySpecification.isPending} onPress={handleSubmit}>{t("actions.save")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <TextField label={t("fields.measuredArea")} value={measuredArea} onChange={setMeasuredArea} inputDir="ltr" />
        <TextField label={t("fields.specificationReference")} value={specRef} onChange={setSpecRef} inputDir="ltr" isRequired />
        <TextField label={t("fields.reason")} value={reason} onChange={setReason} isRequired />
      </div>
    </Dialog>
  );
}

export function VerifyAuthorityDialog({
  entityId,
  unit,
  developmentVersion,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly unit: PropertyUnitDto;
  readonly developmentVersion: number;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const [authorityReference, setAuthorityReference] = useState("");
  const [evidenceReference, setEvidenceReference] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async () => {
    setError(null);
    if (!authorityReference.trim() || !evidenceReference.trim() || !reason.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      await mutations.verifyPropertyAuthority.mutateAsync({
        developmentId: unit.developmentId,
        unitId: unit.id,
        body: { authorityReference: authorityReference.trim(), evidenceReference: evidenceReference.trim(), reason: reason.trim(), expectedVersion: developmentVersion }
      });
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.verifyAuthority")}
      size="small"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.verifyPropertyAuthority.isPending} onPress={handleSubmit}>{t("actions.verifyAuthority")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <TextField label={t("fields.authorityReference")} value={authorityReference} onChange={setAuthorityReference} inputDir="ltr" isRequired />
        <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={setEvidenceReference} inputDir="ltr" isRequired />
        <TextField label={t("fields.reason")} value={reason} onChange={setReason} isRequired />
      </div>
    </Dialog>
  );
}

export function ReleaseUnitDialog({
  entityId,
  unit,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly unit: PropertyUnitDto;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const [targetState, setTargetState] = useState<"Released" | "Withdrawn" | "Blocked">("Released");
  const [authorityReference, setAuthorityReference] = useState("");
  const [evidenceReference, setEvidenceReference] = useState("");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async () => {
    setError(null);
    if (!authorityReference.trim() || !evidenceReference.trim() || !reason.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      await mutations.changePropertyRelease.mutateAsync({
        developmentId: unit.developmentId,
        unitId: unit.id,
        body: { targetState, authorityReference: authorityReference.trim(), evidenceReference: evidenceReference.trim(), reason: reason.trim(), expectedVersion: unit.version }
      });
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.changeRelease")}
      size="small"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.changePropertyRelease.isPending} onPress={handleSubmit}>{t("actions.save")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <Select
          label={t("fields.targetState")}
          selectedKey={targetState}
          onSelectionChange={k => setTargetState((k as "Released" | "Withdrawn" | "Blocked") ?? "Released")}
          options={[
            { id: "Released", label: t("enums.releaseState.Released") },
            { id: "Withdrawn", label: t("enums.releaseState.Withdrawn") },
            { id: "Blocked", label: t("enums.releaseState.Blocked") }
          ]}
        />
        <TextField label={t("fields.authorityReference")} value={authorityReference} onChange={setAuthorityReference} inputDir="ltr" isRequired />
        <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={setEvidenceReference} inputDir="ltr" isRequired />
        <TextField label={t("fields.reason")} value={reason} onChange={setReason} isRequired />
      </div>
    </Dialog>
  );
}

export function CreatePropertyRightDialog({
  entityId,
  unit,
  canVerifyAuthority,
  isOpen,
  onClose
}: {
  readonly entityId: string;
  readonly unit: PropertyUnitDto;
  readonly canVerifyAuthority: boolean;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}): React.JSX.Element {
  const { t } = useTranslation("realEstateDevelopment");
  const getErrorMessage = useRealEstateErrorMessage();
  const mutations = useRealEstateMutations(entityId);
  const [rightCode, setRightCode] = useState("");
  const [rightKind, setRightKind] = useState("Parking");
  const [isExclusive, setIsExclusive] = useState(true);
  const [independenceVerified, setIndependenceVerified] = useState(false);
  const [authorityReference, setAuthorityReference] = useState("");
  const [evidenceReference, setEvidenceReference] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async () => {
    setError(null);
    if (!rightCode.trim() || !authorityReference.trim() || !evidenceReference.trim()) {
      setError(t("messages.errorTitle"));
      return;
    }
    try {
      await mutations.createPropertyRight.mutateAsync({
        body: {
          developmentId: unit.developmentId,
          unitId: unit.id,
          rightCode: rightCode.trim(),
          rightKind,
          isExclusive,
          independenceVerified: canVerifyAuthority ? independenceVerified : false,
          authorityReference: authorityReference.trim(),
          evidenceReference: evidenceReference.trim(),
          conflictAtomIds: []
        }
      });
      setRightCode("");
      onClose();
    } catch (e) {
      setError(getErrorMessage(e));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onClose={onClose}
      title={t("actions.addRight")}
      size="small"
      footer={
        <div className={styles.row}>
          <Button variant="secondary" onPress={onClose}>{t("actions.cancel")}</Button>
          <Button variant="primary" isDisabled={mutations.createPropertyRight.isPending} onPress={handleSubmit}>{t("actions.addRight")}</Button>
        </div>
      }
    >
      <div className={styles.stack}>
        {error && <Alert variant="danger" title={t("messages.errorTitle")}>{error}</Alert>}
        <TextField label={t("fields.rightCode")} value={rightCode} onChange={setRightCode} inputDir="ltr" isRequired />
        <Select
          label={t("fields.rightKind")}
          selectedKey={rightKind}
          onSelectionChange={k => setRightKind(String(k ?? "Parking"))}
          options={RIGHT_KINDS.map(r => ({ id: r, label: t(`enums.rightKind.${r}`) }))}
        />
        <Checkbox isSelected={isExclusive} onChange={setIsExclusive}>{t("fields.isExclusive")}</Checkbox>
        {canVerifyAuthority && (
          <Checkbox isSelected={independenceVerified} onChange={setIndependenceVerified}>{t("fields.independenceVerified")}</Checkbox>
        )}
        <TextField label={t("fields.authorityReference")} value={authorityReference} onChange={setAuthorityReference} inputDir="ltr" isRequired />
        <TextField label={t("fields.evidenceReference")} value={evidenceReference} onChange={setEvidenceReference} inputDir="ltr" isRequired />
      </div>
    </Dialog>
  );
}
