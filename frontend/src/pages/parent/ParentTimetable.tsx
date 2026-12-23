import { useQuery } from "@tanstack/react-query";
import { DashboardLayout } from "@/components/dashboard/DashboardLayout";
import { useParentStudent } from "@/hooks/useParentStudent";
import { ParentChildSelector } from "@/components/parent/ParentChildSelector";
import { parentService } from "@/services/parent.service";
import { localDateYmd } from "@/utils/date";
import { PORTAL_STALE_MS, portalQueryKeys } from "@/lib/query-client";

export default function ParentTimetable() {
  const { children, studentId, activeChild, loading: childLoading, selectStudent } = useParentStudent();
  const date = localDateYmd();
  const timetableQuery = useQuery({
    queryKey: portalQueryKeys.timetable("parent", studentId, date),
    queryFn: async () => {
      const data = await parentService.getTimetablePage(studentId, date);
      const raw = data as Record<string, unknown>;
      const today = Array.isArray(raw.todayitems) ? raw.todayitems : [];
      const week = Array.isArray(raw.weekitems)
        ? raw.weekitems
        : Array.isArray(raw.schedule)
          ? raw.schedule
          : Array.isArray(raw.items)
            ? raw.items
            : [];
      const source = today.length > 0 ? today : week;
      return {
        timetableConfigured:
          today.length === 0 && week.length === 0
            ? false
            : source.length > 0 || Boolean(raw.hasSchedule) || Boolean(raw.hasschedule),
        items: source.map((t) => {
          const row = t as Record<string, unknown>;
          return {
            subject: String(row.subject ?? row.subjectname ?? ""),
            time: String(row.time ?? row.starttime ?? ""),
            staffname: String(row.staffname ?? row.teacher ?? ""),
            day: String(row.day ?? ""),
          };
        }),
      };
    },
    enabled: Boolean(studentId) && !childLoading,
    staleTime: PORTAL_STALE_MS.timetable,
    refetchOnWindowFocus: false,
  });
  const loading = childLoading || timetableQuery.isLoading;
  const items = timetableQuery.data?.items ?? [];
  const timetableConfigured = timetableQuery.isError ? false : (timetableQuery.data?.timetableConfigured ?? true);
  const childName = activeChild?.studentname || "your child";

  return (
    <DashboardLayout role="parent" userName="Parent">
      <div className="mx-auto max-w-lg space-y-4">
        <div>
          <h1 className="text-xl font-bold">Schedule</h1>
          <p className="text-sm text-muted-foreground">Timetable for {childName}</p>
        </div>
        <ParentChildSelector children={children} value={studentId} onChange={selectStudent} loading={childLoading} />
        <ul className="space-y-3">
          {loading ? (
            <>
              <li className="h-16 animate-pulse rounded bg-muted" />
              <li className="h-16 animate-pulse rounded bg-muted" />
            </>
          ) : items.length === 0 ? (
            <li className="rounded-lg border border-dashed p-4 text-sm text-muted-foreground">
              {timetableConfigured
                ? "No classes scheduled for today."
                : "Timetable not set up yet. Ask the school office when the class schedule will be published."}
            </li>
          ) : (
            items.map((item, i) => (
              <li key={i} className="rounded-lg border p-3 text-sm">
                <p className="font-medium">{item.subject}</p>
                <p className="text-muted-foreground text-xs">
                  {[item.day, item.time].filter(Boolean).join(" · ")}
                  {item.staffname ? ` · ${item.staffname}` : ""}
                </p>
              </li>
            ))
          )}
        </ul>
      </div>
    </DashboardLayout>
  );
}
