import { useTranslation } from "react-i18next";
import { Dialog } from "../primitives/dialog.tsx";
import { Button } from "../primitives/button.tsx";
import { LocalDateDisplay } from "../fields/local-date-display.tsx";
import { MoneyDisplay } from "../fields/money-display.tsx";
import { FileTextIcon } from "../primitives/icons.tsx";
import "./business-document-print-dialog.css";

export interface BusinessDocumentPrintLine {
  readonly id: string;
  readonly description: string;
  readonly quantity: number;
  readonly unitCode: string;
  readonly unitPrice: string;
  readonly amount: string;
}

export interface BusinessDocumentPrintTotal {
  readonly label: string;
  readonly amount?: string | null | undefined;
}

export interface BusinessDocumentPrintDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly title: string;
  readonly documentNumber?: string | null | undefined;
  readonly date: string;
  readonly status: string;
  readonly issuerName?: string | undefined;
  readonly partyLabel: string;
  readonly partyName: string;
  readonly currencyCode: string;
  readonly lines: readonly BusinessDocumentPrintLine[];
  readonly totals: readonly BusinessDocumentPrintTotal[];
  readonly language: "ar" | "en";
}

export function BusinessDocumentPrintDialog({ isOpen, onClose, title, documentNumber, date, status, issuerName, partyLabel, partyName, currencyCode, lines, totals, language }: BusinessDocumentPrintDialogProps): React.JSX.Element {
  const { t } = useTranslation("common");
  const print = () => window.print();
  return (
    <Dialog isOpen={isOpen} onOpenChange={(open) => { if (!open) onClose(); }} title={t("documentPrint.previewTitle")} size="large">
      <div className="business-document-print-layout">
        <article className="business-document-paper" id="business-document-paper" dir={language === "ar" ? "rtl" : "ltr"} lang={language}>
          <header className="business-document-header">
            <div>
              <h1>{title}</h1>
              <p className="business-document-number"><bdi dir="ltr">{documentNumber || t("documentPrint.unnumbered")}</bdi></p>
            </div>
            <dl>
              <div><dt>{t("documentPrint.date")}</dt><dd><LocalDateDisplay value={date} /></dd></div>
              <div><dt>{t("documentPrint.status")}</dt><dd>{status}</dd></div>
            </dl>
          </header>
          {issuerName && <section className="business-document-party"><span>{t("documentPrint.issuer")}</span><strong><bdi dir="auto">{issuerName}</bdi></strong></section>}
          <section className="business-document-party">
            <span>{partyLabel}</span>
            <strong><bdi dir="auto">{partyName}</bdi></strong>
          </section>
          <table className="business-document-lines">
            <thead><tr>
              <th className="business-document-sequence">#</th>
              <th>{t("documentPrint.description")}</th>
              <th className="business-document-quantity">{t("documentPrint.quantity")}</th>
              <th className="business-document-money">{t("documentPrint.unitPrice")}</th>
              <th className="business-document-money">{t("documentPrint.amount")}</th>
            </tr></thead>
            <tbody>{lines.map((line, index) => <tr key={line.id}>
              <td className="business-document-sequence">{index + 1}</td>
              <td><bdi dir="auto">{line.description}</bdi></td>
              <td className="business-document-quantity"><bdi dir="ltr">{line.quantity.toLocaleString("en-US", { maximumFractionDigits: 4 })} {line.unitCode}</bdi></td>
              <td className="business-document-money"><MoneyDisplay value={{ amount: line.unitPrice, currency: currencyCode }} /></td>
              <td className="business-document-money"><MoneyDisplay value={{ amount: line.amount, currency: currencyCode }} /></td>
            </tr>)}</tbody>
          </table>
          <section className="business-document-totals" aria-label={t("documentPrint.totals")}>
            {totals.map((item) => <div key={item.label} className="business-document-total-row"><span>{item.label}</span><strong><MoneyDisplay value={{ amount: item.amount ?? "", currency: currencyCode }} /></strong></div>)}
          </section>
        </article>
        <div className="business-document-actions">
          <Button variant="secondary" onPress={onClose}>{t("documentPrint.close")}</Button>
          <Button onPress={print}><FileTextIcon size={16} />{t("documentPrint.print")}</Button>
        </div>
      </div>
    </Dialog>
  );
}
