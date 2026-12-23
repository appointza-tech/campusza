import apiClient from "./api.service";
import { staffService } from "./staff.service";
import { describeApiError } from "@/utils/api-error";
import { readAuthSession } from "@/utils/auth-session";
import { toast } from "@/hooks/use-toast";
import { invalidatePortalReads } from "@/lib/query-client";

function org() {
  return {
    organizationid: staffService.getOrganizationId(),
    // The server checks this signed-in user against the organisation (and, for receipts, the student).
    email: staffService.getSessionEmail() || readAuthSession()?.email?.trim() || "",
  };
}

function receiptFailed(error: unknown) {
  toast({
    title: "Could not open the receipt",
    description: describeApiError(error, "Sign in again and retry."),
    variant: "destructive",
  });
}

async function post<T>(path: string, item: Record<string, unknown>): Promise<T> {
  try {
    const response = await apiClient.post<{ item: T }>(`/campusza/FeeBilling/${path}`, { item: { ...org(), ...item } });
    return response.data.item;
  } catch (error) {
    throw new Error(describeApiError(error, "Could not save."));
  }
}

export type FeeDue = {
  studentfeeid: string;
  studentname: string;
  classname: string;
  title: string;
  duedate: string;
  overduedays: number;
  balance: number;
  duestatus?: string;
};

export type FeeReceiptRow = {
  receiptid: string;
  receiptnumber: string;
  studentid: string;
  studentname: string;
  classname: string;
  rollnumber?: string;
  feeheads: string;
  paymentmode: string;
  paymentreference: string;
  paidon: string;
  amount: number;
  status: string;
  cashier: string;
};

export const feeBillingService = {
  savePlan(item: Record<string, unknown>) {
    return post<string>("SavePlan", item);
  },
  assignPlan(planid: string) {
    return post<number>("AssignPlan", { planid });
  },
  classStudents(academicyear: string, classid: string) {
    return post<{ id: string; name: string }[]>("ClassStudents", { academicyear, classid });
  },
  saveConcession(item: Record<string, unknown>) {
    return post<boolean>("SaveConcession", item);
  },
  recordPayment(item: Record<string, unknown>) {
    return post<{ receiptid: string; receiptnumber: string; amount: number; balance: number }>("RecordPayment", item);
  },
  cancelReceipt(receiptid: string, reason: string) {
    return post<boolean>("CancelReceipt", { receiptid, reason });
  },
  async printReceipt(receiptid: string, papersize: "A4" | "A5", receiptnumber?: string) {
    let html = "";
    try {
      const response = await apiClient.post("/campusza/FeeBilling/Receipt", { item: { ...org(), receiptid, papersize } }, { responseType: "text" });
      html = String(response.data ?? "");
    } catch (error) {
      receiptFailed(error);
      return;
    }
    const popup = window.open("", "_blank");
    if (popup) {
      popup.document.write(html);
      popup.document.close();
      popup.focus();
      popup.print();
      return;
    }
    const blob = new Blob([html], { type: "text/html;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = `Receipt-${receiptnumber || receiptid}.html`;
    link.click();
    URL.revokeObjectURL(url);
  },
  async downloadReceipt(receiptid: string, receiptnumber?: string) {
    let blob: Blob;
    try {
      const response = await apiClient.post(
        "/campusza/FeeBilling/ReceiptPdf",
        { item: { ...org(), receiptid, papersize: "A4" } },
        { responseType: "blob" }
      );
      blob = response.data as Blob;
    } catch (error) {
      receiptFailed(error);
      return;
    }
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = `Receipt-${receiptnumber || receiptid}.pdf`;
    link.click();
    URL.revokeObjectURL(url);
  },
  receipts(search = "", studentid = "") {
    return post<FeeReceiptRow[]>("Receipts", { search, studentid });
  },
  dues(item: Record<string, unknown>) {
    return post<FeeDue[]>("Dues", item);
  },
  async duesExcel(item: Record<string, unknown>) {
    const response = await apiClient.post("/campusza/FeeBilling/DuesExcel", { item: { ...org(), ...item } }, { responseType: "blob" });
    const url = URL.createObjectURL(response.data as Blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = "Fee-dues.xlsx";
    link.click();
    URL.revokeObjectURL(url);
  },
  async sendReminder(item: Record<string, unknown>) {
    const sent = await post<number>("SendReminder", item);
    await invalidatePortalReads("notices");
    return sent;
  },
  daily(date: string) {
    return post<{ total: number; bymode: { label: string; amount: number }[]; bycashier: { label: string; amount: number }[] }>("Daily", { date });
  },
};
