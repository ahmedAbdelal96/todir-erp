import React, { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Dialog } from "../../../../components/primitives/dialog.tsx";
import { Button } from "../../../../components/primitives/button.tsx";
import { TextField } from "../../../../components/primitives/text-field.tsx";
import { Checkbox } from "../../../../components/primitives/checkbox.tsx";
import { LocalDateField } from "../../../../components/fields/local-date-field.tsx";
import { useInventoryMutations, useInventoryScope } from "../../hooks/use-inventory-queries.ts";
import { mapInventoryError } from "../../services/inventory-error-map.ts";

export interface ReceiveTransferModalProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly legalEntityId: string;
  readonly transferId: string;
  readonly remainingQuantity: number;
}

export function ReceiveTransferModal({
  isOpen,
  onClose,
  legalEntityId,
  transferId,
  remainingQuantity
}: ReceiveTransferModalProps): React.JSX.Element | null {
  const { t } = useTranslation("inventory");
  const today = useInventoryScope().today;

  const [quantity, setQuantity] = useState(String(remainingQuantity > 0 ? remainingQuantity : 1));
  const [opDate, setOpDate] = useState(today);
  const [postDate, setPostDate] = useState(today);
  const [isDamaged, setIsDamaged] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const idempotencyKey = useRef(`rcv-trf-${crypto.randomUUID()}`);
  const idempotencyPayload = useRef<string | null>(null);

  const { receiveTransfer } = useInventoryMutations(legalEntityId);

  useEffect(() => {
    if (!isOpen) return;
    idempotencyKey.current = `rcv-trf-${crypto.randomUUID()}`;
    idempotencyPayload.current = null;
    setIsDamaged(false);
  }, [isOpen, transferId]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setErrorMessage(null);

    const numQty = parseFloat(quantity);
    if (isNaN(numQty) || numQty <= 0) {
      setErrorMessage(t("errors.quantityInvalid"));
      return;
    }
    if (postDate < opDate) {
      setErrorMessage(t("errors.postingBeforeOperationInvalid"));
      return;
    }

    try {
      const destinationStatus = isDamaged ? "Damaged" : "Available";
      const payload = `${numQty}|${opDate}|${postDate}|${destinationStatus}`;
      if (idempotencyPayload.current !== payload) {
        idempotencyKey.current = `rcv-trf-${crypto.randomUUID()}`;
        idempotencyPayload.current = payload;
      }
      await receiveTransfer.mutateAsync({
        transferId,
        request: {
          quantity: numQty,
          idempotencyKey: idempotencyKey.current,
          operationalDate: opDate,
          postingDate: postDate,
          destinationStatus
        }
      });
      onClose();
    } catch (err) {
      const mapped = mapInventoryError(err);
      setErrorMessage(t(mapped.messageKey as any, { defaultValue: mapped.fallbackAr }));
    }
  };

  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(open) => !open && onClose()}
      title={t("transfers.receiveAction")}
      size="small"
    >
      <form onSubmit={handleSubmit} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {errorMessage && (
          <div role="alert" style={{ padding: "0.75rem", backgroundColor: "#fee2e2", border: "1px solid #ef4444", borderRadius: "var(--radius-sm)", color: "#b91c1c", fontSize: "0.875rem" }}>
            {errorMessage}
          </div>
        )}

        <TextField
          label={`${t("transfers.receivedQuantity")} (${t("transfers.remainingInTransit")}: ${remainingQuantity})`}
          value={quantity}
          onChange={setQuantity}
          isRequired
        />

        <Checkbox isSelected={isDamaged} onChange={setIsDamaged}>
          {t("transfers.receiveDamaged")}
        </Checkbox>

        <LocalDateField
          label={t("operations.operationalDate")}
          value={opDate}
          onChange={(val) => setOpDate(val ?? today)}
        />

        <LocalDateField
          label={t("operations.postingDate")}
          value={postDate}
          onChange={(val) => setPostDate(val ?? today)}
        />

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem", marginTop: "0.5rem" }}>
          <Button variant="secondary" onPress={onClose}>
            {t("common.cancel")}
          </Button>
          <Button variant="primary" type="submit" isLoading={receiveTransfer.isPending}>
            {receiveTransfer.isPending ? t("common.saving") : t("transfers.receiveAction")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
