import apiClient, { ActionRes } from "./api.service";
import type { GradePeriod, GradePeriodScope } from "@/models/grade-period.model";
import { toApiTime } from "@/models/grade-period.model";
import { staffService } from "./staff.service";
import { invalidatePortalReads } from "@/lib/query-client";

class GradePeriodService {
  private static instance: GradePeriodService;
  private readonly endpoint = "/campusza/gradeperiod";

  private constructor() {}

  public static getInstance(): GradePeriodService {
    if (!GradePeriodService.instance) {
      GradePeriodService.instance = new GradePeriodService();
    }
    return GradePeriodService.instance;
  }

  private getOrganizationId(): string {
    return staffService.getOrganizationId();
  }

  private getSessionEmail(): string {
    return staffService.getSessionEmail();
  }

  private scopePayload(scope?: GradePeriodScope): Record<string, string> {
    return {
      academicyearid: scope?.academicYearId ?? "",
      academicyearname: scope?.academicYearName ?? "",
      termid: scope?.termId ?? "",
      termname: scope?.termName ?? "",
    };
  }

  private mapFromServer(data: any): GradePeriod {
    const start =
      data?.starttime ?? data?.startTime ?? data?.start_time ?? "";
    const end = data?.endtime ?? data?.endTime ?? data?.end_time ?? "";
    return {
      id: data?.id || "",
      organizationId: data?.organizationid ?? data?.organizationId ?? "",
      gradeId: data?.gradeid ?? data?.gradeId ?? "",
      gradeName: data?.gradename ?? data?.gradeName ?? "",
      academicYearId: data?.academicyearid ?? data?.academicYearId ?? "",
      academicYearName: data?.academicyearname ?? data?.academicYearName ?? "",
      termId: data?.termid ?? data?.termId ?? "",
      termName: data?.termname ?? data?.termName ?? "",
      periodCode: data?.periodcode ?? data?.periodCode ?? "",
      periodName: data?.periodname ?? data?.periodName ?? "",
      startTime: typeof start === "string" ? start : String(start ?? ""),
      endTime: typeof end === "string" ? end : String(end ?? ""),
      displayOrder: data?.displayorder ?? data?.displayOrder ?? 0,
      isActive: data?.isactive ?? data?.isActive ?? true,
      createdAt: data?.createdat ?? data?.createdAt,
      updatedAt: data?.updatedat ?? data?.updatedAt,
      createdBy: data?.createdby ?? data?.createdBy,
      updatedBy: data?.updatedby ?? data?.updatedBy,
    };
  }

  private mapToServer(data: Partial<GradePeriod>): Record<string, unknown> {
    return {
      id: data.id || "",
      organizationid: data.organizationId || this.getOrganizationId(),
      email: this.getSessionEmail(),
      gradeid: data.gradeId || "",
      gradename: data.gradeName || "",
      academicyearid: data.academicYearId || "",
      academicyearname: data.academicYearName || "",
      termid: data.termId || "",
      termname: data.termName || "",
      periodcode: data.periodCode || "",
      periodname: data.periodName || "",
      starttime: toApiTime(data.startTime || ""),
      endtime: toApiTime(data.endTime || ""),
      displayorder: data.displayOrder ?? 0,
      isactive: data.isActive ?? true,
    };
  }

  public async getByGrade(gradeId: string, scope?: GradePeriodScope): Promise<GradePeriod[]> {
    if (!gradeId) return [];
    const response = await apiClient.post<ActionRes<GradePeriod[]>>(`${this.endpoint}/Select`, {
      item: {
        id: "",
        organizationid: this.getOrganizationId(),
        email: this.getSessionEmail(),
        gradeid: gradeId,
        ...this.scopePayload(scope),
      },
    });
    const raw = response.data.item;
    if (!Array.isArray(raw)) return [];
    return raw.map((r) => this.mapFromServer(r)).sort((a, b) => a.displayOrder - b.displayOrder);
  }

  public async getAll(scope?: GradePeriodScope): Promise<GradePeriod[]> {
    const response = await apiClient.post<ActionRes<GradePeriod[]>>(`${this.endpoint}/Select`, {
      item: {
        id: "",
        organizationid: this.getOrganizationId(),
        email: this.getSessionEmail(),
        gradeid: "",
        ...this.scopePayload(scope),
      },
    });
    const raw = response.data.item;
    if (!Array.isArray(raw)) return [];
    return raw.map((r) => this.mapFromServer(r));
  }

  public async save(data: Partial<GradePeriod>): Promise<GradePeriod> {
    const response = await apiClient.post<ActionRes<GradePeriod>>(`${this.endpoint}/Save`, {
      item: this.mapToServer(data),
    });
    await invalidatePortalReads("timetable");
    return this.mapFromServer(response.data.item);
  }

  public async delete(id: string): Promise<boolean> {
    const response = await apiClient.post<ActionRes<boolean>>(`${this.endpoint}/Delete`, {
      item: { id, organizationid: this.getOrganizationId() },
    });
    await invalidatePortalReads("timetable");
    return response.data.item;
  }

  public async replaceSchedule(
    gradeId: string,
    gradeName: string,
    periods: Array<{
      periodCode: string;
      periodName: string;
      startTime: string;
      endTime: string;
      displayOrder: number;
    }>,
    scope: GradePeriodScope
  ): Promise<GradePeriod[]> {
    const response = await apiClient.post<ActionRes<GradePeriod[]>>(`${this.endpoint}/ReplaceSchedule`, {
      item: {
        organizationid: this.getOrganizationId(),
        email: this.getSessionEmail(),
        gradeid: gradeId,
        gradename: gradeName,
        ...this.scopePayload(scope),
        periods: periods.map((p) => ({
          periodcode: p.periodCode,
          periodname: p.periodName,
          starttime: toApiTime(p.startTime),
          endtime: toApiTime(p.endTime),
          displayorder: p.displayOrder,
        })),
      },
    });
    const raw = response.data.item;
    await invalidatePortalReads("timetable");
    if (!Array.isArray(raw)) return [];
    return raw.map((r) => this.mapFromServer(r)).sort((a, b) => a.displayOrder - b.displayOrder);
  }

  public async copyToGrade(
    fromGradeId: string,
    toGradeId: string,
    toGradeName: string,
    scope: GradePeriodScope
  ): Promise<GradePeriod[]> {
    const response = await apiClient.post<ActionRes<GradePeriod[]>>(`${this.endpoint}/CopyToGrade`, {
      item: {
        organizationid: this.getOrganizationId(),
        email: this.getSessionEmail(),
        fromgradeid: fromGradeId,
        togradeid: toGradeId,
        togradename: toGradeName,
        ...this.scopePayload(scope),
      },
    });
    const raw = response.data.item;
    await invalidatePortalReads("timetable");
    if (!Array.isArray(raw)) return [];
    return raw.map((r) => this.mapFromServer(r));
  }
}

export const gradePeriodService = GradePeriodService.getInstance();
