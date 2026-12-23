import { useQuery } from "@tanstack/react-query";
import { DashboardLayout } from "@/components/dashboard/DashboardLayout";
import { ParentChildSelector } from "@/components/parent/ParentChildSelector";
import { useParentStudent } from "@/hooks/useParentStudent";
import { parentService } from "@/services/parent.service";
import { formatShortDate, localDateYmd } from "@/utils/date";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { PORTAL_STALE_MS, portalQueryKeys } from "@/lib/query-client";

function mapSubjects(data: unknown) {
  const raw = data as Record<string, unknown>;
  return Array.isArray(raw.subjects)
    ? raw.subjects.map((s) => {
        const g = s as Record<string, unknown>;
        return {
          subject: String(g.subject ?? ""),
          homework: Array.isArray(g.homework)
            ? g.homework.map((h) => {
                const item = h as Record<string, unknown>;
                return {
                  title: String(item.title ?? ""),
                  duedate: String(item.duedate ?? ""),
                };
              })
            : [],
        };
      })
    : [];
}

export default function ParentHomework() {
  const { children, studentId, loading: childLoading, selectStudent } = useParentStudent();
  const date = localDateYmd();
  const homeworkQuery = useQuery({
    queryKey: portalQueryKeys.homework("parent", studentId, date),
    queryFn: async () => mapSubjects(await parentService.getHomeworkPage(studentId, date)),
    enabled: Boolean(studentId) && !childLoading,
    staleTime: PORTAL_STALE_MS.homework,
    refetchOnWindowFocus: false,
  });
  const subjects = homeworkQuery.data ?? [];
  const loading = childLoading || homeworkQuery.isLoading;

  return (
    <DashboardLayout role="parent" userName="Parent">
      <div className="mx-auto max-w-lg space-y-4">
        <h1 className="text-xl font-bold">Homework</h1>
        <ParentChildSelector children={children} value={studentId} onChange={selectStudent} loading={childLoading} />
        {loading ? (
          <p className="text-sm text-muted-foreground">Loading…</p>
        ) : subjects.length === 0 ? (
          <p className="text-sm text-muted-foreground">No homework for today.</p>
        ) : (
          subjects.map((g) => (
            <Card key={g.subject}>
              <CardHeader>
                <CardTitle className="text-base">{g.subject}</CardTitle>
              </CardHeader>
              <CardContent className="space-y-2">
                {g.homework.map((h, i) => (
                  <div key={i} className="text-sm">
                    <p className="font-medium">{h.title}</p>
                    {h.duedate ? <p className="text-xs text-muted-foreground">Due {formatShortDate(h.duedate)}</p> : null}
                  </div>
                ))}
              </CardContent>
            </Card>
          ))
        )}
      </div>
    </DashboardLayout>
  );
}
