import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { DashboardLayout } from "@/components/dashboard/DashboardLayout";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useToast } from "@/hooks/use-toast";
import { useOrgType } from "@/hooks/use-org-type";
import { pageService, mapReferenceValuesFromPage } from "@/services/page.service";
import { examService } from "@/services/exam.service";
import { referenceValueService } from "@/services/reference-value.service";
import type { ExamSession, ExamSeries } from "@/models/exam.model";
import {
  ReferenceValueCategory,
  getReferenceValuesByCategory,
  resolveReferenceValueName,
  type ReferenceValue,
} from "@/models/referencevalue.model";
import {
  buildGradePlannerRows,
  buildPlannerRowsForSubjects,
  classMatchesGrade,
  dateWithinSeries,
  defaultMarksForExamType,
  getGradeSubjectIds,
  toApiTime,
  type GradePlannerRow,
} from "@/utils/examGradePlanner";
import { withGradeSubjectIdsForScope } from "@/utils/grade-period-scope";
import { classService } from "@/services/class.service";
import { formatDateRange, formatShortDate } from "@/utils/date";
import { describeApiError } from "@/utils/api-error";
import { orgTerms } from "@/utils/org-terminology";
import { ArrowLeft, CalendarDays, Loader2 } from "lucide-react";
import { ExamValidationSummaryDialog } from "@/components/exams/ExamValidationSummaryDialog";
import { collegeService } from "@/services/college.service";
import { formatAcademicYear } from "@/utils/academic-year-format";

function isSubjectNotConfiguredMessage(msg: string): boolean {
  return /not configured for this (class or grade|section or semester)/i.test(msg);
}

type ClassOption = {
  id: string;
  name: string;
  grade: string;
  gradeRefId: string;
  section: string;
  termId: string;
  admissionBatchId: string;
};

function gradeStorageKey(seriesId: string) {
  return `campusza_exam_series_grade_${seriesId}`;
}

const AdminExamSeriesDetail = () => {
  const { seriesId = "" } = useParams();
  const { toast } = useToast();
  const [loading, setLoading] = useState(true);
  const [publishBusy, setPublishBusy] = useState(false);
  const [publishDialogOpen, setPublishDialogOpen] = useState(false);
  const [publishErrors, setPublishErrors] = useState<string[]>([]);
  const [series, setSeries] = useState<ExamSeries | null>(null);
  const [sessions, setSessions] = useState<ExamSession[]>([]);
  const [classOptions, setClassOptions] = useState<ClassOption[]>([]);
  const [referenceValues, setReferenceValues] = useState<ReferenceValue[]>([]);
  const [gradeRefs, setGradeRefs] = useState<ReferenceValue[]>([]);
  const [selectedGradeId, setSelectedGradeId] = useState("");
  const [selectedSectionId, setSelectedSectionId] = useState("");
  const [sectionSubjectIds, setSectionSubjectIds] = useState<string[]>([]);
  const [sectionSubjectNames, setSectionSubjectNames] = useState<Record<string, string>>({});
  const [subjectNamesById, setSubjectNamesById] = useState<Record<string, string>>({});
  const [gradePlannerRows, setGradePlannerRows] = useState<GradePlannerRow[]>([]);
  const [gradeStartTime, setGradeStartTime] = useState("09:00");
  const [gradeEndTime, setGradeEndTime] = useState("10:00");
  const [gradeSaveBusy, setGradeSaveBusy] = useState(false);
  const [eligibilityGaps, setEligibilityGaps] = useState<
    { subjectId: string; subjectName: string }[]
  >([]);
  const [addingSubjectId, setAddingSubjectId] = useState("");

  const load = useCallback(async () => {
    if (!seriesId) return;
    setLoading(true);
    try {
      // Load everything this page needs in parallel instead of one request after another.
      const [page, grades, allSeries, sessionRows] = await Promise.all([
        pageService.getAdminExamsPage(),
        referenceValueService.getByCategory(ReferenceValueCategory.GRADE),
        examService.selectSeries(),
        examService.selectSessions(seriesId),
      ]);
      setReferenceValues(
        mapReferenceValuesFromPage(Array.isArray(page.referencevalues) ? page.referencevalues : []) as ReferenceValue[]
      );
      setClassOptions(
        (Array.isArray(page.classoptions) ? page.classoptions : []).map((row) => {
          const item = row as Record<string, unknown>;
          return {
            id: String(item.id ?? ""),
            name: String(item.name ?? ""),
            grade: String(item.grade ?? ""),
            gradeRefId: String(item.graderefid ?? item.grade ?? ""),
            section: String(item.section ?? ""),
            termId: String(item.termid ?? ""),
            admissionBatchId: String(item.admissionbatchid ?? ""),
          };
        })
      );
      setGradeRefs(grades.filter((g) => g.isActive !== false));
      const current = allSeries.find((s) => s.id === seriesId) ?? null;
      setSeries(current);
      setSessions(sessionRows);
    } catch {
      toast({ title: "Failed to load exam series", variant: "destructive" });
    } finally {
      setLoading(false);
    }
  }, [seriesId, toast]);

  useEffect(() => {
    load();
  }, [load]);

  const grades = useMemo(
    () => getReferenceValuesByCategory(referenceValues, ReferenceValueCategory.GRADE),
    [referenceValues]
  );

  const gradeOptions = useMemo(() => {
    const byId = new Map<string, ReferenceValue>();
    for (const g of gradeRefs) byId.set(g.id, g);
    for (const g of grades) {
      if (!byId.has(g.id)) byId.set(g.id, g);
    }
    return Array.from(byId.values()).sort((a, b) => (a.displayOrder ?? 0) - (b.displayOrder ?? 0));
  }, [gradeRefs, grades]);

  const selectedGrade = useMemo(
    () => gradeOptions.find((g) => g.id === selectedGradeId),
    [gradeOptions, selectedGradeId]
  );

  const { isCollege: orgIsCollege, ready: orgReady } = useOrgType();
  const collegeSections = useMemo(() => {
    const withBatch = classOptions.filter((c) => String(c.admissionBatchId || "").trim());
    if (withBatch.length === 0) return [];
    if (!series?.termId) return withBatch;
    const forTerm = withBatch.filter((c) => !c.termId || c.termId === series.termId);
    return forTerm.length > 0 ? forTerm : withBatch;
  }, [classOptions, series?.termId]);

  const isCollegeExamMode = orgIsCollege || collegeSections.length > 0;
  const examTerms = orgTerms(isCollegeExamMode);

  const classesForSelectedGrade = useMemo(() => {
    if (!series?.termId) return [];
    if (isCollegeExamMode) {
      return collegeSections.filter((c) => c.id === selectedSectionId);
    }
    if (!selectedGrade) return [];
    return classOptions.filter(
      (c) =>
        c.termId === series.termId &&
        classMatchesGrade(c.gradeRefId, c.grade, selectedGrade)
    );
  }, [classOptions, collegeSections, isCollegeExamMode, selectedGrade, selectedSectionId, series?.termId]);

  const gradeClassIds = useMemo(
    () => classesForSelectedGrade.map((c) => c.id),
    [classesForSelectedGrade]
  );

  const defaultGradeId = useMemo(() => {
    if (isCollegeExamMode || !series?.termId || gradeOptions.length === 0) return "";
    const stored = sessionStorage.getItem(gradeStorageKey(seriesId));
    if (stored && gradeOptions.some((g) => g.id === stored)) {
      const g = gradeOptions.find((x) => x.id === stored)!;
      const hasClasses = classOptions.some(
        (c) => c.termId === series.termId && classMatchesGrade(c.gradeRefId, c.grade, g)
      );
      if (hasClasses) return stored;
    }
    const withClasses = gradeOptions.find((g) =>
      classOptions.some(
        (c) => c.termId === series.termId && classMatchesGrade(c.gradeRefId, c.grade, g)
      )
    );
    return withClasses?.id ?? gradeOptions[0]?.id ?? "";
  }, [gradeOptions, classOptions, isCollegeExamMode, series?.termId, seriesId]);

  useEffect(() => {
    if (isCollegeExamMode) return;
    if (selectedGradeId || !defaultGradeId) return;
    setSelectedGradeId(defaultGradeId);
  }, [defaultGradeId, isCollegeExamMode, selectedGradeId]);

  useEffect(() => {
    if (isCollegeExamMode) return;
    if (selectedGradeId && seriesId) {
      sessionStorage.setItem(gradeStorageKey(seriesId), selectedGradeId);
    }
  }, [isCollegeExamMode, selectedGradeId, seriesId]);

  useEffect(() => {
    if (!isCollegeExamMode || selectedSectionId || collegeSections.length === 0) return;
    const stored = sessionStorage.getItem(gradeStorageKey(seriesId));
    const match = collegeSections.find((c) => c.id === stored);
    setSelectedSectionId(match?.id ?? collegeSections[0].id);
  }, [collegeSections, isCollegeExamMode, selectedSectionId, seriesId]);

  useEffect(() => {
    if (!isCollegeExamMode || !selectedSectionId || !seriesId) return;
    sessionStorage.setItem(gradeStorageKey(seriesId), selectedSectionId);
  }, [isCollegeExamMode, selectedSectionId, seriesId]);

  useEffect(() => {
    if (!isCollegeExamMode || collegeSections.length === 0) {
      setSubjectNamesById({});
      return;
    }
    let cancelled = false;
    Promise.all(collegeSections.map((c) => classService.getById(c.id)))
      .then((classes) => {
        if (cancelled) return;
        const names: Record<string, string> = {};
        for (const cls of classes) {
          for (const s of cls.subjects || []) {
            const id = String(s.subjectId || s.id || "").trim();
            const name = String(s.subjectName || "").trim();
            if (id && name) names[id] = name;
          }
        }
        setSubjectNamesById(names);
      })
      .catch(() => {
        if (!cancelled) setSubjectNamesById({});
      });
    return () => {
      cancelled = true;
    };
  }, [collegeSections, isCollegeExamMode]);

  useEffect(() => {
    if (!isCollegeExamMode || !selectedSectionId) {
      setSectionSubjectIds([]);
      setSectionSubjectNames({});
      return;
    }
    let cancelled = false;
    classService
      .getById(selectedSectionId)
      .then(async (cls) => {
        if (cancelled) return;
        const names: Record<string, string> = {};
        const ids = (cls.subjects || [])
          .map((s) => {
            const id = String(s.subjectId || s.id || "").trim();
            if (id) names[id] = s.subjectName || id;
            return id;
          })
          .filter(Boolean);

        // If no subjects explicitly attached on class, fetch semester subjects from college structure
        if (ids.length === 0) {
          try {
            const [progressList, coursesList] = await Promise.all([
              collegeService.progress().catch(() => []),
              collegeService.courses().catch(() => []),
            ]);
            if (cancelled) return;
            const prog = progressList.find((p) => p.classes?.some((c) => c.id === selectedSectionId));
            if (prog) {
              for (const course of coursesList) {
                const sem = course.semesters?.find((s) => s.id === prog.coursesemesterid);
                if (sem && Array.isArray(sem.subjects)) {
                  for (const sub of sem.subjects) {
                    const sid = String(sub.id || "").trim();
                    if (sid && !ids.includes(sid)) {
                      ids.push(sid);
                      names[sid] = sub.subjectname || sub.subjectcode || sid;
                    }
                  }
                }
              }
            }
          } catch {
            /* ignore */
          }
        }

        setSectionSubjectIds(ids);
        setSectionSubjectNames(names);
        setSubjectNamesById((prev) => ({ ...prev, ...names }));
      })
      .catch(() => {
        if (!cancelled) {
          setSectionSubjectIds([]);
          setSectionSubjectNames({});
        }
      });
    return () => {
      cancelled = true;
    };
  }, [isCollegeExamMode, selectedSectionId]);

  const seriesExamTypeName = useMemo(() => {
    if (!series?.examTypeRefId) return "";
    return (
      resolveReferenceValueName(
        referenceValues,
        ReferenceValueCategory.ASSESSMENT,
        series.examTypeRefId
      ) || ""
    );
  }, [referenceValues, series?.examTypeRefId]);

  useEffect(() => {
    if (isCollegeExamMode) {
      if (!selectedSectionId || gradeClassIds.length === 0) {
        setGradePlannerRows([]);
        return;
      }
      setGradePlannerRows(
        buildPlannerRowsForSubjects(
          sectionSubjectIds,
          referenceValues,
          gradeClassIds,
          sessions,
          sectionSubjectNames,
          seriesExamTypeName,
          { fallbackToAllSubjects: false },
        )
      );
      return;
    }
    if (!selectedGrade || gradeClassIds.length === 0) {
      setGradePlannerRows([]);
      return;
    }
    setGradePlannerRows(
      buildGradePlannerRows(
        selectedGrade,
        referenceValues,
        gradeClassIds,
        sessions,
        seriesExamTypeName,
        { fallbackToAllSubjects: false },
      )
    );
  }, [
    isCollegeExamMode,
    selectedSectionId,
    sectionSubjectIds,
    sectionSubjectNames,
    selectedGrade,
    gradeClassIds,
    referenceValues,
    sessions,
    seriesExamTypeName,
  ]);

  const seriesStatus = String(series?.status || "").trim().toLowerCase();
  const statusKey = seriesStatus.replace(/\s+/g, "");
  const seriesEditable = statusKey === "draft" || statusKey === "scheduled" || statusKey === "";
  const canPublishDates =
    sessions.length > 0 && (seriesStatus === "draft" || seriesStatus === "scheduled");
  const resultsPublished = statusKey === "resultspublished";
  const datesPublished = ["published", "inprogress", "completed"].includes(statusKey);
  const statusText = resultsPublished
    ? "Results published"
    : datesPublished
      ? "Dates published"
      : seriesStatus === "scheduled"
        ? "Scheduled"
        : seriesStatus === "cancelled"
          ? "Cancelled"
          : seriesStatus === "draft"
            ? "Draft"
            : series?.status || "";
  const yearLabel = formatAcademicYear(
    resolveReferenceValueName(referenceValues, ReferenceValueCategory.ACADEMIC_YEAR, series?.academicYear) ||
      series?.academicYear ||
      ""
  );

  const publishDisabledReason =
    seriesStatus === "published"
      ? "Exam dates are already published"
      : seriesStatus === "cancelled"
      ? "Cannot publish dates for a cancelled series"
      : resultsPublished
      ? "Results for this series are already published"
      : datesPublished
      ? "Exam dates are already published"
      : sessions.length === 0
      ? "Add exam sessions to the timetable first"
      : undefined;

  const startPublishExamDates = async () => {
    if (!seriesId || !canPublishDates) return;
    setPublishBusy(true);
    try {
      const result = await examService.validateSeries(seriesId);
      const errors = result.errors ?? [];
      setPublishErrors(errors);
      setPublishDialogOpen(true);
    } catch {
      toast({ title: "Could not validate series", variant: "destructive" });
    } finally {
      setPublishBusy(false);
    }
  };

  const confirmPublishExamDates = async () => {
    if (!seriesId) return;
    setPublishBusy(true);
    try {
      if (seriesStatus === "draft") {
        await examService.scheduleSeries(seriesId);
      }
      await examService.publishSeries(seriesId);
      toast({
        title: "Exam dates published",
        description: "Students can see these exams on their timetable.",
      });
      setPublishDialogOpen(false);
      const allSeries = await examService.selectSeries();
      setSeries(allSeries.find((s) => s.id === seriesId) ?? null);
      setSessions(await examService.selectSessions(seriesId));
    } catch (error: unknown) {
      toast({
        title: "Publish failed",
        description: describeApiError(error, "See server message."),
        variant: "destructive",
      });
    } finally {
      setPublishBusy(false);
    }
  };

  const applySlotToAllRows = (start: string, end: string) => {
    setGradeStartTime(start);
    setGradeEndTime(end);
    setGradePlannerRows((prev) =>
      prev.map((r) => ({ ...r, startTime: start, endTime: end }))
    );
  };

  const applyDefaultTimesToAll = () => {
    setGradePlannerRows((prev) =>
      prev.map((r) => ({
        ...r,
        startTime: gradeStartTime,
        endTime: gradeEndTime,
      }))
    );
  };

  const updatePlannerRow = (subjectId: string, patch: Partial<GradePlannerRow>) => {
    setGradePlannerRows((prev) =>
      prev.map((r) => (r.subjectId === subjectId ? { ...r, ...patch } : r))
    );
  };

  const syncDuration = (start: string, end: string) => {
    const toMinutes = (t: string) => {
      const [h, m] = t.split(":").map(Number);
      return (h || 0) * 60 + (m || 0);
    };
    const diff = Math.max(0, toMinutes(end) - toMinutes(start));
    return diff || 30;
  };

  const addSubjectToGradeNow = async (subjectId: string, subjectName: string) => {
    if (!selectedGrade || isCollegeExamMode) return;
    const yearId = String(series?.academicYear || "").trim();
    const termId = String(series?.termId || "").trim();
    setAddingSubjectId(subjectId);
    try {
      const existingIds = getGradeSubjectIds(selectedGrade);
      const nextIds = existingIds.includes(subjectId) ? existingIds : [...existingIds, subjectId];
      const updatedGrade = await referenceValueService.update({
        ...selectedGrade,
        metadata: withGradeSubjectIdsForScope(
          selectedGrade.metadata as Record<string, unknown> | undefined,
          yearId,
          termId,
          nextIds
        ),
      });
      setGradeRefs((prev) => prev.map((g) => (g.id === updatedGrade.id ? updatedGrade : g)));
      setReferenceValues((prev) => prev.map((g) => (g.id === updatedGrade.id ? updatedGrade : g)));

      for (const opt of classesForSelectedGrade) {
        const cls = await classService.getById(opt.id);
        const already = (cls.subjects || []).some((s) => s.subjectId === subjectId);
        if (already) continue;
        await classService.update({
          ...cls,
          subjects: [
            ...(cls.subjects || []),
            {
              id: crypto.randomUUID(),
              subjectId,
              subjectName,
              teacherId: "",
              teacherName: "",
              weeklyHours: 0,
              isOptional: false,
              organizationId: cls.organizationId || "",
              isActive: true,
            },
          ],
        });
      }

      setEligibilityGaps((prev) => prev.filter((g) => g.subjectId !== subjectId));
      toast({
        title: "Subject added",
        description: `${subjectName} is on ${selectedGrade.name}. Save the timetable again.`,
      });
    } catch {
      toast({
        title: "Could not add subject",
        description: `Try Admin → Schedule → Save ${examTerms.grade.toLowerCase()} subjects for ${selectedGrade.name}.`,
        variant: "destructive",
      });
    } finally {
      setAddingSubjectId("");
    }
  };

  const saveGradePlanner = async () => {
    if (!seriesId || !series) return;
    if (isCollegeExamMode ? !selectedSectionId : !selectedGrade) return;
    setEligibilityGaps([]);
    if (gradeClassIds.length === 0) {
      toast({
        title: isCollegeExamMode ? "No section selected" : "No classes for this grade",
        description: isCollegeExamMode
          ? "Choose a section such as BSC-CS · 2026-29 · Sem 1 · A."
          : "Add classes for the series term with this grade on Admin → Classes.",
        variant: "destructive",
      });
      return;
    }
    const toSave = gradePlannerRows.filter((r) => r.examDate.trim());
    if (toSave.length === 0) {
      toast({
        title: "Pick at least one exam date",
        description: "Enter a date for each subject you want in this timetable.",
        variant: "destructive",
      });
      return;
    }
    for (const row of toSave) {
      if (!dateWithinSeries(row.examDate, series.startDate, series.endDate)) {
        toast({
          title: "Date outside series",
          description: `${row.subjectName}: choose a date between ${formatShortDate(series.startDate)} and ${formatShortDate(series.endDate)}.`,
          variant: "destructive",
        });
        return;
      }
      const max = Number(row.maxMarks);
      const pass = Number(row.passingMarks);
      if (!Number.isFinite(max) || max <= 0) {
        toast({
          title: "Max marks required",
          description: `${row.subjectName}: enter max marks greater than 0.`,
          variant: "destructive",
        });
        return;
      }
      if (!Number.isFinite(pass) || pass < 0 || pass > max) {
        toast({
          title: "Pass marks invalid",
          description: `${row.subjectName}: pass marks must be between 0 and max (${max}).`,
          variant: "destructive",
        });
        return;
      }
    }

    setGradeSaveBusy(true);
    const errors: string[] = [];
    const gaps: { subjectId: string; subjectName: string }[] = [];
    let savedCount = 0;
    try {
      for (const row of toSave) {
        const rowStart = toApiTime(row.startTime || gradeStartTime, "09:00:00");
        const rowEnd = toApiTime(row.endTime || gradeEndTime, "10:00:00");
        const durationMinutes = syncDuration(rowStart, rowEnd);
        try {
          await examService.saveSession({
            id: row.sessionId,
            examSeriesId: seriesId,
            subjectId: row.subjectId,
            examDate: row.examDate.slice(0, 10),
            startTime: rowStart,
            endTime: rowEnd,
            durationMinutes,
            maxMarks: Number(row.maxMarks),
            passingMarks: Number(row.passingMarks),
            classIds: gradeClassIds,
          });
          savedCount += 1;
        } catch (error: unknown) {
          const msg =
            error && typeof error === "object" && "response" in error
              ? String(
                  (error as { response?: { data?: { message?: string } } }).response?.data?.message ?? ""
                )
              : error instanceof Error
                ? error.message
                : "Save failed";
          if (isSubjectNotConfiguredMessage(msg)) {
            gaps.push({ subjectId: row.subjectId, subjectName: row.subjectName });
          } else {
            errors.push(`${row.subjectName}: ${msg || "Could not save"}`);
          }
        }
      }
      await load();
      if (gaps.length > 0) setEligibilityGaps(gaps);
      if (errors.length === 0 && gaps.length === 0) {
        const targetName = isCollegeExamMode
          ? collegeSections.find((c) => c.id === selectedSectionId)?.name || "section"
          : selectedGrade?.name || "grade";
        toast({
          title: "Timetable saved",
          description: isCollegeExamMode
            ? `${savedCount} exam session(s) for ${targetName}.`
            : `${savedCount} exam session(s) for ${targetName}. Plan other ${examTerms.grades.toLowerCase()} from the dropdown if needed.`,
        });
      } else if (errors.length > 0) {
        toast({
          title: "Some sessions could not be saved",
          description: errors.slice(0, 3).join(" · "),
          variant: "destructive",
        });
      }
    } finally {
      setGradeSaveBusy(false);
    }
  };

  const focusGradeForSession = (session: ExamSession) => {
    const firstClassId = session.classIds?.[0];
    const cls = classOptions.find((c) => c.id === firstClassId);
    if (cls) {
      if (isCollegeExamMode && cls.admissionBatchId) {
        setSelectedSectionId(cls.id);
      } else {
        const grade = gradeOptions.find((g) => classMatchesGrade(cls.gradeRefId, cls.grade, g));
        if (grade) setSelectedGradeId(grade.id);
      }
    }
    requestAnimationFrame(() => {
      document.getElementById("grade-planner")?.scrollIntoView({ behavior: "smooth", block: "start" });
    });
  };

  const classLabel = (id: string) => {
    const c = classOptions.find((x) => x.id === id);
    if (!c) return id;
    const name = (c.name || "").trim();
    if (name) return name;
    return [c.grade, c.section].filter(Boolean).join(" · ") || id;
  };

  const subjectLabel = (subjectId: string) => {
    const id = (subjectId || "").trim();
    if (!id) return "";
    return (
      subjectNamesById[id] ||
      sectionSubjectNames[id] ||
      resolveReferenceValueName(referenceValues, ReferenceValueCategory.SUBJECT, id) ||
      id
    );
  };

  return (
    <DashboardLayout role="admin">
      <div className="space-y-6">
        <div className="flex flex-wrap items-center gap-3 justify-between">
          <div className="flex items-center gap-3 min-w-0">
            <Button variant="ghost" size="icon" asChild>
              <Link to="/admin/exams">
                <ArrowLeft className="h-5 w-5" />
              </Link>
            </Button>
            <div className="min-w-0">
              <h1 className="text-2xl font-display font-bold truncate">{series?.name || "Exam series"}</h1>
              <p className="text-muted-foreground text-sm">
                {series?.startDate && series?.endDate
                  ? formatDateRange(series.startDate, series.endDate)
                  : ""}
                {yearLabel ? ` · ${yearLabel}` : ""}
                {statusText ? ` · ${statusText}` : ""}
                {orgReady ? ` · ${examTerms.planByGrade}` : ""}
              </p>
            </div>
          </div>
          <Button
            type="button"
            disabled={!canPublishDates || publishBusy}
            title={publishDisabledReason}
            onClick={() => void startPublishExamDates()}
          >
            {publishBusy ? <Loader2 className="h-4 w-4 mr-2 animate-spin" /> : null}
            {resultsPublished ? "Published" : datesPublished ? "Dates published" : "Publish exam dates"}
          </Button>
        </div>

        <Card id="grade-planner">
          <CardHeader>
            <CardTitle className="flex items-center gap-2">
              <CalendarDays className="h-5 w-5" aria-hidden />
              {orgReady ? examTerms.gradeTimetable : "Timetable"}
            </CardTitle>
            <CardDescription>
              Same day with morning and evening papers: give each subject its own start and end time (times must not
              overlap for the same students). Subjects come from{" "}
              {isCollegeExamMode ? "the section/semester" : "Admin → Schedule"}.
            </CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            {!seriesEditable ? (
              <p className="text-sm rounded-md border border-amber-500/40 bg-amber-500/10 px-3 py-2 text-amber-900 dark:text-amber-100">
                {series?.status === "Cancelled"
                  ? "This series is cancelled and can't be edited."
                  : resultsPublished
                    ? "Results are published. Session dates stay locked."
                    : "Published series can't be edited."}
              </p>
            ) : null}
            <div className="grid gap-4 md:grid-cols-3">
              <div>
                <Label>{isCollegeExamMode ? "Section" : "Grade"}</Label>
                {isCollegeExamMode ? (
                  <Select
                    value={selectedSectionId}
                    onValueChange={setSelectedSectionId}
                    disabled={!seriesEditable}
                  >
                    <SelectTrigger aria-label="Section">
                      <SelectValue placeholder="Select section" />
                    </SelectTrigger>
                    <SelectContent>
                      {collegeSections.map((c) => (
                        <SelectItem key={c.id} value={c.id}>
                          {c.name || [c.grade, c.section].filter(Boolean).join(" · ") || c.id}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                ) : (
                <Select
                  value={selectedGradeId}
                  onValueChange={setSelectedGradeId}
                  disabled={!seriesEditable}
                >
                  <SelectTrigger aria-label="Grade">
                    <SelectValue placeholder="Select grade" />
                  </SelectTrigger>
                  <SelectContent>
                    {gradeOptions.map((g) => (
                      <SelectItem key={g.id} value={g.id}>
                        {g.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                )}
              </div>
              <div>
                <Label>Default start time</Label>
                <Input
                  type="time"
                  value={gradeStartTime}
                  onChange={(e) => setGradeStartTime(e.target.value)}
                  disabled={!seriesEditable}
                />
              </div>
              <div>
                <Label>Default end time</Label>
                <Input
                  type="time"
                  value={gradeEndTime}
                  onChange={(e) => setGradeEndTime(e.target.value)}
                  disabled={!seriesEditable}
                />
              </div>
            </div>

            <div className="flex flex-wrap gap-2 items-center">
              <span className="text-sm text-muted-foreground">Quick slot (all subjects):</span>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={!seriesEditable}
                onClick={() => applySlotToAllRows("09:00", "12:00")}
              >
                Morning 9–12
              </Button>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={!seriesEditable}
                onClick={() => applySlotToAllRows("14:00", "17:00")}
              >
                Afternoon 2–5
              </Button>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={!seriesEditable}
                onClick={() => applySlotToAllRows("16:00", "18:00")}
              >
                Evening 4–6
              </Button>
              <Button
                type="button"
                size="sm"
                variant="ghost"
                disabled={!seriesEditable}
                onClick={applyDefaultTimesToAll}
              >
                Apply default times to all
              </Button>
            </div>

            {(isCollegeExamMode ? selectedSectionId : selectedGrade) && classesForSelectedGrade.length > 0 ? (
              <p className="text-sm text-muted-foreground">
                Applies to {isCollegeExamMode ? "section" : `${classesForSelectedGrade.length} class(es)`}:{" "}
                {classesForSelectedGrade.map((c) => classLabel(c.id)).join("; ")}
              </p>
            ) : isCollegeExamMode && !selectedSectionId ? (
              <p className="text-sm text-amber-700 dark:text-amber-400">
                Choose a section to plan exams and marks.
              </p>
            ) : selectedGrade ? (
              <p className="text-sm text-amber-700 dark:text-amber-400">
                No {examTerms.classesLower} for this {examTerms.grade.toLowerCase()} in the exam series term. Check
                term on each {examTerms.classSingularLower} under Admin → {examTerms.classes}.
              </p>
            ) : null}

            {(isCollegeExamMode ? selectedSectionId : selectedGrade) &&
            gradePlannerRows.length === 0 &&
            classesForSelectedGrade.length > 0 ? (
              isCollegeExamMode ? (
                <div className="space-y-1 rounded-md border border-blue-200 bg-blue-50 px-3 py-2 text-sm text-blue-900 dark:border-blue-800 dark:bg-blue-950/40 dark:text-blue-100">
                  <p>
                    No subjects are linked to this section/semester yet. Link subjects on{" "}
                    <Link to="/admin/courses" className="font-medium underline underline-offset-2">
                      Courses
                    </Link>{" "}
                    or{" "}
                    <Link to="/admin/classes" className="font-medium underline underline-offset-2">
                      Sections
                    </Link>{" "}
                    before scheduling exams.
                  </p>
                </div>
              ) : (
                <p className="text-sm text-muted-foreground">
                  No subjects on this grade. Open{" "}
                  <Link to="/admin/schedule" className="font-medium underline underline-offset-2 text-foreground">
                    Admin → Schedule
                  </Link>
                  , select this grade, and save grade subjects first.
                </p>
              )
            ) : null}

            {gradePlannerRows.length > 0 ? (
              <>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>Subject</TableHead>
                      <TableHead>Exam date</TableHead>
                      <TableHead>Start</TableHead>
                      <TableHead>End</TableHead>
                      <TableHead>Max</TableHead>
                      <TableHead>Pass</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {gradePlannerRows.map((row) => (
                      <TableRow key={row.subjectId}>
                        <TableCell>{row.subjectName}</TableCell>
                        <TableCell>
                          <Input
                            type="date"
                            value={row.examDate}
                            min={series?.startDate?.slice(0, 10)}
                            max={series?.endDate?.slice(0, 10)}
                            disabled={!seriesEditable}
                            onChange={(e) => updatePlannerRow(row.subjectId, { examDate: e.target.value })}
                          />
                        </TableCell>
                        <TableCell>
                          <Input
                            type="time"
                            value={row.startTime}
                            disabled={!seriesEditable}
                            onChange={(e) => updatePlannerRow(row.subjectId, { startTime: e.target.value })}
                          />
                        </TableCell>
                        <TableCell>
                          <Input
                            type="time"
                            value={row.endTime}
                            disabled={!seriesEditable}
                            onChange={(e) => updatePlannerRow(row.subjectId, { endTime: e.target.value })}
                          />
                        </TableCell>
                        <TableCell>
                          <Input
                            type="number"
                            min={1}
                            step={1}
                            className="w-20"
                            value={row.maxMarks}
                            disabled={!seriesEditable}
                            aria-label={`${row.subjectName} max marks`}
                            onChange={(e) => {
                              const maxMarks = Number(e.target.value);
                              updatePlannerRow(row.subjectId, {
                                maxMarks,
                                passingMarks:
                                  Number(row.passingMarks) > maxMarks ? maxMarks : row.passingMarks,
                              });
                            }}
                          />
                        </TableCell>
                        <TableCell>
                          <Input
                            type="number"
                            min={0}
                            step={1}
                            className="w-20"
                            value={row.passingMarks}
                            disabled={!seriesEditable}
                            aria-label={`${row.subjectName} pass marks`}
                            onChange={(e) =>
                              updatePlannerRow(row.subjectId, { passingMarks: Number(e.target.value) })
                            }
                          />
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
                <p className="text-xs text-muted-foreground">
                  {seriesExamTypeName
                    ? `Defaults for ${seriesExamTypeName}: max ${defaultMarksForExamType(seriesExamTypeName).maxMarks}, pass ${defaultMarksForExamType(seriesExamTypeName).passingMarks}. `
                    : null}
                  Example: Maths and English both on 5 Dec — set Maths 09:00–11:00 and English 14:00–16:00. Overlapping
                  times on the same date for the same {examTerms.grade.toLowerCase()} will fail validation.
                </p>
                {eligibilityGaps.length > 0 ? (
                  <div className="space-y-2 rounded-md border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-900 dark:border-amber-800 dark:bg-amber-950/40 dark:text-amber-100">
                    {eligibilityGaps.map((gap) => (
                      <p key={gap.subjectId}>
                        {gap.subjectName} isn&apos;t added to {isCollegeExamMode ? "this section/semester" : (selectedGrade?.name || "this grade")} yet —{" "}
                        {isCollegeExamMode ? (
                          <Link
                            to="/admin/courses"
                            className="font-medium underline underline-offset-2"
                          >
                            Link subject on Courses
                          </Link>
                        ) : (
                          <button
                            type="button"
                            className="font-medium underline underline-offset-2 disabled:opacity-60"
                            disabled={addingSubjectId === gap.subjectId}
                            onClick={() => void addSubjectToGradeNow(gap.subjectId, gap.subjectName)}
                          >
                            {addingSubjectId === gap.subjectId ? "Adding…" : "Add it now"}
                          </button>
                        )}
                      </p>
                    ))}
                  </div>
                ) : null}
                {isCollegeExamMode && selectedSectionId && sectionSubjectIds.length === 0 ? (
                  <div className="space-y-1 rounded-md border border-blue-200 bg-blue-50 px-3 py-2 text-sm text-blue-900 dark:border-blue-800 dark:bg-blue-950/40 dark:text-blue-100">
                    <p>
                      No subjects are linked to this section yet. Link subjects on{" "}
                      <Link to="/admin/courses" className="font-medium underline underline-offset-2">
                        Courses
                      </Link>{" "}
                      or{" "}
                      <Link to="/admin/classes" className="font-medium underline underline-offset-2">
                        Sections
                      </Link>{" "}
                      before scheduling exams.
                    </p>
                  </div>
                ) : null}
                <Button onClick={saveGradePlanner} disabled={!seriesEditable || gradeSaveBusy}>
                  {gradeSaveBusy ? "Saving…" : "Save timetable"}
                </Button>
              </>
            ) : null}
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>All sessions</CardTitle>
            <CardDescription>
              Every {examTerms.grade.toLowerCase()} you saved appears here. Use Edit to jump to that{" "}
              {examTerms.grade.toLowerCase()} in the planner above.
            </CardDescription>
          </CardHeader>
          <CardContent>
            {loading ? (
              <p className="text-sm text-muted-foreground" aria-live="polite">
                Loading sessions…
              </p>
            ) : sessions.length === 0 ? (
              <p className="text-sm text-muted-foreground">
                No sessions yet. Choose a {examTerms.grade.toLowerCase()} above and save dates for each subject.
              </p>
            ) : (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>Subject</TableHead>
                    <TableHead>Date</TableHead>
                    <TableHead>Time</TableHead>
                    <TableHead>Duration</TableHead>
                    <TableHead>Max / pass</TableHead>
                    <TableHead>{examTerms.classes}</TableHead>
                    <TableHead>Status</TableHead>
                    <TableHead />
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {sessions.map((s) => (
                    <TableRow key={s.id}>
                      <TableCell>{subjectLabel(s.subjectId || "")}</TableCell>
                      <TableCell>{formatShortDate(s.examDate)}</TableCell>
                      <TableCell>
                        {s.startTime?.slice(0, 5)} – {s.endTime?.slice(0, 5)}
                      </TableCell>
                      <TableCell>{s.durationMinutes} min</TableCell>
                      <TableCell>
                        {s.maxMarks} / {s.passingMarks}
                      </TableCell>
                      <TableCell className="max-w-xs truncate">
                        {(s.classIds || []).map(classLabel).join(", ")}
                      </TableCell>
                      <TableCell>{s.status}</TableCell>
                      <TableCell>
                        <Button
                          size="sm"
                          variant="ghost"
                          disabled={!seriesEditable}
                          onClick={() => focusGradeForSession(s)}
                        >
                          Edit in planner
                        </Button>
                        <Button size="sm" variant="link" asChild>
                          <Link to={`/admin/exams/${seriesId}/sessions/${s.id}/seating`}>Seating</Link>
                        </Button>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </CardContent>
        </Card>
      </div>

      <ExamValidationSummaryDialog
        open={publishDialogOpen}
        onOpenChange={setPublishDialogOpen}
        title="Publish exam dates?"
        description={
          publishErrors.length
            ? "Fix validation issues before continuing."
            : "Validation passed. This publishes the exam dates for students (schedules first if still Draft)."
        }
        errors={publishErrors}
        confirmLabel="Publish exam dates"
        onConfirm={() => void confirmPublishExamDates()}
        confirming={publishBusy}
      />
    </DashboardLayout>
  );
};

export default AdminExamSeriesDetail;
