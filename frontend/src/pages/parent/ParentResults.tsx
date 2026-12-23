import { useEffect, useState } from "react";
import { DashboardLayout } from "@/components/dashboard/DashboardLayout";
import { ParentChildSelector } from "@/components/parent/ParentChildSelector";
import { useParentStudent } from "@/hooks/useParentStudent";
import { parentService } from "@/services/parent.service";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { describeApiError } from "@/utils/api-error";
import { PORTAL_STALE_MS, portalQueryKeys, queryClient } from "@/lib/query-client";

type ResultSubject = {
  subjectname: string;
  marksobtained?: number;
  maxmarks: number;
  attendancestatus: string;
  passed?: boolean;
};

type ResultView = {
  examseriesname: string;
  percentage?: number;
  totalobtained?: number;
  totalmax?: number;
  subjects: ResultSubject[];
};

function num(v: unknown): number | undefined {
  if (v == null || v === "") return undefined;
  const n = Number(v);
  return Number.isFinite(n) ? n : undefined;
}

export default function ParentResults() {
  const { children, studentId, loading: childLoading, selectStudent } = useParentStudent();
  const [series, setSeries] = useState<{ examseriesid: string; name: string; publishedat: string }[]>([]);
  const [seriesLoading, setSeriesLoading] = useState(false);
  const [selectedSeries, setSelectedSeries] = useState("");
  const [result, setResult] = useState<ResultView | null>(null);
  const [resultLoading, setResultLoading] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    if (childLoading || !studentId) return;
    let cancelled = false;
    setSelectedSeries("");
    setResult(null);
    setError("");
    setSeriesLoading(true);
    queryClient
      .fetchQuery({
        queryKey: portalQueryKeys.results("parent", studentId),
        queryFn: () => parentService.getResultsList(studentId),
        staleTime: PORTAL_STALE_MS.results,
      })
      .then((data) => {
        if (cancelled) return;
        const raw = data as Record<string, unknown>;
        const list = Array.isArray(raw.series)
          ? raw.series.map((s) => {
              const row = s as Record<string, unknown>;
              return {
                examseriesid: String(row.examseriesid ?? ""),
                name: String(row.name ?? ""),
                publishedat: String(row.publishedat ?? ""),
              };
            })
          : [];
        setSeries(list);
        if (list[0]) setSelectedSeries(list[0].examseriesid);
      })
      .catch((e) => {
        if (cancelled) return;
        setSeries([]);
        setError(describeApiError(e, "Could not load results. Try again."));
      })
      .finally(() => {
        if (!cancelled) setSeriesLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [studentId, childLoading]);

  useEffect(() => {
    if (!studentId || !selectedSeries) return;
    let cancelled = false;
    setResultLoading(true);
    setError("");
    queryClient
      .fetchQuery({
        queryKey: portalQueryKeys.results("parent", studentId, selectedSeries),
        queryFn: () => parentService.getStudentResults(studentId, selectedSeries),
        staleTime: PORTAL_STALE_MS.results,
      })
      .then((data) => {
        if (cancelled) return;
        const raw = data as Record<string, unknown>;
        setResult({
          examseriesname: String(raw.examseriesname ?? ""),
          percentage: num(raw.percentage),
          totalobtained: num(raw.totalobtained),
          totalmax: num(raw.totalmax),
          subjects: Array.isArray(raw.subjects)
            ? raw.subjects.map((s) => {
                const row = s as Record<string, unknown>;
                return {
                  subjectname: String(row.subjectname ?? ""),
                  marksobtained: num(row.marksobtained),
                  maxmarks: Number(row.maxmarks ?? 0),
                  attendancestatus: String(row.attendancestatus ?? ""),
                  passed: typeof row.passed === "boolean" ? row.passed : undefined,
                };
              })
            : [],
        });
      })
      .catch((e) => {
        if (cancelled) return;
        setResult(null);
        setError(describeApiError(e, "These results are not available yet."));
      })
      .finally(() => {
        if (!cancelled) setResultLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [studentId, selectedSeries]);

  const busy = childLoading || seriesLoading;

  return (
    <DashboardLayout role="parent" userName="Parent">
      <div className="mx-auto max-w-lg space-y-4">
        <h1 className="text-xl font-bold">Published results</h1>
        <ParentChildSelector children={children} value={studentId} onChange={selectStudent} loading={childLoading} />
        {busy ? <p className="text-sm text-muted-foreground">Loading results…</p> : null}
        {error ? (
          <Card>
            <CardContent className="pt-5 text-sm text-destructive">{error}</CardContent>
          </Card>
        ) : null}
        {!busy && !error && studentId && series.length === 0 ? (
          <Card>
            <CardContent className="pt-5 text-sm text-muted-foreground">
              No results published yet. They will show here as soon as they are published.
            </CardContent>
          </Card>
        ) : null}
        {series.length > 0 ? (
          <div className="flex flex-wrap gap-2">
            {series.map((s) => (
              <Button
                key={s.examseriesid}
                size="sm"
                variant={selectedSeries === s.examseriesid ? "default" : "outline"}
                onClick={() => setSelectedSeries(s.examseriesid)}
              >
                {s.name || "Exam"}
              </Button>
            ))}
          </div>
        ) : null}
        {resultLoading ? <p className="text-sm text-muted-foreground">Loading marks…</p> : null}
        {result && !resultLoading ? (
          <Card>
            <CardHeader className="pb-2">
              <CardTitle className="text-base">{result.examseriesname || "Result"}</CardTitle>
              {result.percentage != null ? (
                <p className="text-lg font-semibold">
                  Overall: {result.percentage.toFixed(1)}%
                  {result.totalobtained != null && result.totalmax != null
                    ? ` (${result.totalobtained} / ${result.totalmax})`
                    : ""}
                </p>
              ) : null}
            </CardHeader>
            <CardContent>
              {result.subjects.length === 0 ? (
                <p className="text-sm text-muted-foreground">No subject marks in this result.</p>
              ) : (
                <ul className="space-y-1">
                  {result.subjects.map((s, i) => {
                    const absent = s.attendancestatus.toLowerCase() === "absent";
                    return (
                      <li key={i} className="flex justify-between gap-3 border-b py-2 text-sm last:border-b-0">
                        <span>{s.subjectname}</span>
                        <span className={s.passed === false ? "font-medium text-destructive" : "font-medium"}>
                          {absent ? "Absent" : s.marksobtained != null ? s.marksobtained : "—"} / {s.maxmarks}
                        </span>
                      </li>
                    );
                  })}
                </ul>
              )}
            </CardContent>
          </Card>
        ) : null}
      </div>
    </DashboardLayout>
  );
}
