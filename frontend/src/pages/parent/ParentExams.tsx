import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { DashboardLayout } from "@/components/dashboard/DashboardLayout";
import { ParentChildSelector } from "@/components/parent/ParentChildSelector";
import { useParentStudent } from "@/hooks/useParentStudent";
import { parentService } from "@/services/parent.service";
import { formatDisplayDate, localDateYmd } from "@/utils/date";
import { PORTAL_STALE_MS, portalQueryKeys } from "@/lib/query-client";

type ExamRow = { subjectname: string; examdate: string; starttime: string; seriesname: string };

export default function ParentExams() {
  const { children, studentId, loading: childLoading, selectStudent } = useParentStudent();
  const examsQuery = useQuery({
    queryKey: portalQueryKeys.exams("parent", studentId),
    queryFn: async () => {
      const data = await parentService.getExamTimetablePage(studentId);
      const raw = data as Record<string, unknown>;
      return Array.isArray(raw.exams)
        ? raw.exams.map((e) => {
            const row = e as Record<string, unknown>;
            return {
              subjectname: String(row.subjectname ?? ""),
              examdate: String(row.examdate ?? "").slice(0, 10),
              starttime: String(row.starttime ?? ""),
              seriesname: String(row.seriesname ?? ""),
            };
          })
        : [];
    },
    enabled: Boolean(studentId) && !childLoading,
    staleTime: PORTAL_STALE_MS.exams,
    refetchOnWindowFocus: false,
  });
  const exams = examsQuery.data ?? [];
  const loading = childLoading || examsQuery.isLoading;

  const { upcoming, past } = useMemo(() => {
    const today = localDateYmd();
    const sorted = [...exams].sort((a, b) => (a.examdate + a.starttime).localeCompare(b.examdate + b.starttime));
    return {
      upcoming: sorted.filter((e) => !e.examdate || e.examdate >= today),
      past: sorted.filter((e) => e.examdate && e.examdate < today).reverse(),
    };
  }, [exams]);

  const renderRow = (e: ExamRow, i: number, muted = false) => (
    <li key={i} className={`rounded-lg border p-3 text-sm ${muted ? "opacity-70" : ""}`}>
      <p className="font-medium">{e.subjectname || "Exam"}</p>
      <p className="text-muted-foreground text-xs">
        {[e.seriesname, e.examdate ? formatDisplayDate(e.examdate) : "", e.starttime].filter(Boolean).join(" · ")}
      </p>
    </li>
  );

  return (
    <DashboardLayout role="parent" userName="Parent">
      <div className="mx-auto max-w-lg space-y-4">
        <h1 className="text-xl font-bold">Exam schedule</h1>
        <ParentChildSelector children={children} value={studentId} onChange={selectStudent} loading={childLoading} />
        <h2 className="text-sm font-semibold">Upcoming</h2>
        <ul className="space-y-3">
          {loading ? (
            <li className="text-sm text-muted-foreground">Loading…</li>
          ) : upcoming.length === 0 ? (
            <li className="text-sm text-muted-foreground">No upcoming published exams.</li>
          ) : (
            upcoming.map((e, i) => renderRow(e, i))
          )}
        </ul>
        {past.length > 0 ? (
          <details className="space-y-2">
            <summary className="cursor-pointer text-sm font-semibold">Past exams ({past.length})</summary>
            <ul className="mt-2 space-y-3">{past.map((e, i) => renderRow(e, i, true))}</ul>
          </details>
        ) : null}
      </div>
    </DashboardLayout>
  );
}
