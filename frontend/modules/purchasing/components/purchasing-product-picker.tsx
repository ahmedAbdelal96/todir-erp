import React from "react";
import { useTranslation } from "react-i18next";
import { ProductPicker } from "../../catalog/public.ts";

export interface PurchasingProductPickerProps {
  readonly value?: string | null | undefined;
  readonly onChange: (variantId: string, product: { templateId: string; name: string; sku: string; uom: string; isStocked: boolean }) => void;
  readonly isRequired?: boolean | undefined;
  readonly label?: string | undefined;
  readonly disabled?: boolean | undefined;
}

/** Purchase lines select an active Catalog product variant, never a local fixture. */
export function PurchasingProductPicker({
  value,
  onChange,
  isRequired = false,
  label,
  disabled = false
}: PurchasingProductPickerProps): React.JSX.Element {
  const { t } = useTranslation("purchasing");

  return (
    <ProductPicker
      label={label}
      value={value ?? undefined}
      onChange={(selection) => {
        onChange(selection.variantId, {
          templateId: selection.templateId,
          name: selection.displayName,
          sku: selection.sku ?? "",
          uom: selection.baseUomCode ?? "",
          isStocked: selection.isStocked ?? true
        });
      }}
      isRequired={isRequired}
      isDisabled={disabled}
      enableQuickCreate={false}
      placeholder={t("products.searchPlaceholder")}
    />
  );
}
