import { QueryClient } from "@tanstack/react-query";

export const PORTAL_STALE_MS = {
  homework: 5 * 60 * 1000,
  timetable: 5 * 60 * 1000,
  notices: 5 * 60 * 1000,
  attendance: 5 * 60 * 1000,
  exams: 15 * 60 * 1000,
  results: 30 * 60 * 1000,
  dashboard: 5 * 60 * 1000,
} as const;

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 60 * 1000,
      refetchOnWindowFocus: false,
      retry: 1,
    },
  },
});

export const portalQueryKeys = {
  homework: (scope: string, studentId: string, date: string) =>
    ["portal", "homework", scope, studentId, date] as const,
  timetable: (scope: string, studentId: string, date: string) =>
    ["portal", "timetable", scope, studentId, date] as const,
  notices: (scope: string, studentId = "") =>
    ["portal", "notices", scope, studentId] as const,
  attendance: (scope: string, studentId: string) =>
    ["portal", "attendance", scope, studentId] as const,
  exams: (scope: string, studentId: string) =>
    ["portal", "exams", scope, studentId] as const,
  results: (scope: string, studentId: string, seriesId = "") =>
    ["portal", "results", scope, studentId, seriesId] as const,
  dashboard: (scope: string, studentId: string) =>
    ["portal", "dashboard", scope, studentId] as const,
};

export function invalidatePortalReads(slice?: keyof typeof PORTAL_STALE_MS | "all") {
  if (!slice || slice === "all") {
    return queryClient.invalidateQueries({ queryKey: ["portal"] });
  }
  return queryClient.invalidateQueries({ queryKey: ["portal", slice] });
}
