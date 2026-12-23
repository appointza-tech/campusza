import { useEffect, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { DashboardLayout } from "@/components/dashboard/DashboardLayout";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Badge } from "@/components/ui/badge";
import { Avatar, AvatarFallback, AvatarImage } from "@/components/ui/avatar";
import {
  studentPortalService,
  type StudentDashboardPage,
} from "@/services/student-portal.service";
import { formatDisplayDate, formatShortDate } from "@/utils/date";
import {
  Bell,
  BookOpen,
  CalendarCheck,
  CalendarDays,
  ChevronRight,
  ClipboardList,
  TrendingUp,
  Wallet,
} from "lucide-react";
import { cn } from "@/lib/utils";
import { studentClassLine } from "@/utils/class-label";
import { collegeService, isCollegeInstitution } from "@/services/college.service";
import { orgTerms } from "@/utils/org-terminology";
import { PORTAL_STALE_MS, portalQueryKeys } from "@/lib/query-client";

const emptyPage = (): StudentDashboardPage => ({
  studentid: "",
  studentname: "",
  admissionnumber: "",
  photourl: "",
  classname: "",
  grade: "",
  section: "",
  academicyear: "",
  academicyearlabel: "",
  classteachername: "",
  greetingdate: "",
  attendancepercent: "—",
  attendanceinsufficientdata: false,
  lowattendancewarning: false,
  presentdays: 0,
  absentdays: 0,
  homeworkpendingcount: 0,
  latestpublishedresultpercent: "—",
  latestpublishedseriesname: "",
  previouspublishedresultpercent: "",
  upcomingexamcount: 0,
  noticecount: 0,
  todaytimetable: [],
  pendinghomework: [],
  recentattendance: [],
  attendancecalendar: [],
  latestresultsubjects: [],
  notices: [],
  calendarevents: [],
  upcomingexams: [],
});

function greetingPrefix(): string {
  const h = new Date().getHours();
  if (h < 12) return "Good morning";
  if (h < 17) return "Good afternoon";
  return "Good evening";
}

function firstName(full: string): string {
  const t = full.trim();
  if (!t) return "Student";
  return t.split(/\s+/)[0] ?? t;
}

function slotStatusLabel(status: string): string {
  switch (status) {
    case "completed":
      return "Completed";
    case "ongoing":
      return "Now";
    case "upcoming":
      return "Upcoming";
    default:
      return "Later";
  }
}

function slotStatusClass(status: string): string {
  switch (status) {
    case "completed":
      return "bg-muted text-muted-foreground";
    case "ongoing":
      return "bg-primary/15 text-primary";
    case "upcoming":
      return "bg-secondary/15 text-secondary-foreground";
    default:
      return "bg-muted/80 text-muted-foreground";
  }
}

function calendarDotClass(status: string): string {
  if (status.toLowerCase().includes("present") || status === "Present") return "bg-emerald-500";
  if (status.toLowerCase().includes("absent") || status === "Absent") return "bg-destructive";
  if (status.toLowerCase().includes("late") || status === "Late") return "bg-amber-500";
  return "bg-muted";
}

function sessionCard(): Partial<StudentDashboardPage> {
  try {
    const raw = JSON.parse(localStorage.getItem("campusza_user") || "{}") as Record<string, unknown>;
    return {
      studentname: String(raw.displayname || raw.displayName || ""),
      classname: String(raw.classname || raw.className || ""),
      photourl: String(raw.photourl || raw.photoUrl || ""),
    };
  } catch {
    return {};
  }
}

export default function StudentDashboard() {
  const [rollNumber] = useState(() => {
    try {
      const raw = JSON.parse(localStorage.getItem("campusza_user") || "{}") as Record<string, unknown>;
      return String(raw.rollnumber || raw.rollNumber || "");
    } catch {
      return "";
    }
  });
  const [studentId] = useState(() => {
    try {
      const raw = JSON.parse(localStorage.getItem("campusza_user") || "{}") as Record<string, unknown>;
      return String(raw.studentId || raw.studentid || "");
    } catch {
      return "";
    }
  });
  const [isCollege, setIsCollege] = useState(false);
  const termsMap = orgTerms(isCollege);
  const dashboardQuery = useQuery({
    queryKey: portalQueryKeys.dashboard("student", studentId),
    queryFn: () => studentPortalService.getDashboard(),
    staleTime: PORTAL_STALE_MS.attendance,
    refetchOnWindowFocus: false,
  });
  const page = dashboardQuery.data ?? { ...emptyPage(), ...sessionCard() };
  const loading = dashboardQuery.isLoading;
  const error = dashboardQuery.isError;

  useEffect(() => {
    let cancelled = false;
    collegeService
      .institution()
      .then((info) => {
        if (!cancelled) setIsCollege(Boolean(info.iscollege) || isCollegeInstitution(info.institutiontype));
      })
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, []);

  const classLabel = useMemo(
    () =>
      studentClassLine({
        className: page.classname,
        grade: page.grade,
        section: page.section,
        roll: rollNumber,
        year: page.academicyearlabel || page.academicyear,
        classNoun: termsMap.classNoun,
      }),
    [page, rollNumber, termsMap.classNoun],
  );

  const resultTrend =
    page.previouspublishedresultpercent && page.latestpublishedresultpercent !== "—"
      ? `${page.previouspublishedresultpercent} → ${page.latestpublishedresultpercent}`
      : "";

  return (
    <DashboardLayout role="student" userName={page.studentname || "Student"}>
      <div className="mx-auto w-full max-w-lg space-y-5 pb-2 lg:max-w-4xl lg:space-y-6">
        <section className="space-y-3">
          <div className="flex items-start gap-3">
            <Avatar className="h-14 w-14 ring-2 ring-primary/20">
              {page.photourl ? <AvatarImage src={page.photourl} alt="" /> : null}
              <AvatarFallback className="text-lg font-semibold bg-primary/10 text-primary">
                {firstName(page.studentname).slice(0, 2).toUpperCase()}
              </AvatarFallback>
            </Avatar>
            <div className="min-w-0 flex-1">
              <h1 className="text-xl font-display font-bold leading-tight sm:text-2xl">
                {greetingPrefix()}, {firstName(page.studentname)}!
              </h1>
              {classLabel ? (
                <p className="text-sm text-muted-foreground mt-0.5 truncate">{classLabel}</p>
              ) : null}
              <div className="flex flex-wrap gap-x-3 gap-y-1 text-xs text-muted-foreground mt-1">
                {page.admissionnumber ? <span>Adm. {page.admissionnumber}</span> : null}
                {rollNumber ? <span>Roll no. {rollNumber}</span> : null}
                {page.classteachername && page.classteachername !== "—" ? (
                  <span>
                    {isCollege ? "Section advisor" : "Class teacher"}: {page.classteachername}
                  </span>
                ) : null}
                {page.greetingdate ? <span>{formatDisplayDate(page.greetingdate)}</span> : null}
              </div>
            </div>
          </div>
          {error && !loading ? (
            <p className="text-sm text-destructive">Could not load dashboard. Try again shortly.</p>
          ) : null}
        </section>

        <section className="grid grid-cols-2 gap-2.5 sm:grid-cols-3 lg:grid-cols-6">
          <Link to="/student/profile" className="block">
            <Card className="shadow-sm h-full hover:border-primary/40 transition-colors">
              <CardHeader className="pb-1 pt-3 px-3">
                <CardTitle className="text-[10px] sm:text-xs font-medium text-muted-foreground flex items-center gap-1">
                  <CalendarCheck className="w-3.5 h-3.5" /> Attendance
                </CardTitle>
              </CardHeader>
              <CardContent className="px-3 pb-3">
                {loading ? (
                  <div className="h-7 w-14 animate-pulse rounded bg-muted" />
                ) : (
                  <p className="text-xl sm:text-2xl font-bold">{page.attendancepercent}</p>
                )}
                <p className="text-[10px] text-muted-foreground mt-0.5 truncate">
                  {[page.classname, page.academicyearlabel || page.academicyear]
                    .map((v) => String(v || "").trim())
                    .filter(Boolean)
                    .join(" · ") || "This year"}
                </p>
              </CardContent>
            </Card>
          </Link>
          <Link to="/student/homework" className="block">
            <Card className="shadow-sm h-full hover:border-primary/40 transition-colors">
              <CardHeader className="pb-1 pt-3 px-3">
                <CardTitle className="text-[10px] sm:text-xs font-medium text-muted-foreground flex items-center gap-1">
                  <BookOpen className="w-3.5 h-3.5" /> Homework
                </CardTitle>
              </CardHeader>
              <CardContent className="px-3 pb-3">
                {loading ? (
                  <div className="h-7 w-10 animate-pulse rounded bg-muted" />
                ) : (
                  <p className="text-xl sm:text-2xl font-bold">{page.homeworkpendingcount}</p>
                )}
                <p className="text-[10px] text-muted-foreground mt-0.5">To follow up</p>
              </CardContent>
            </Card>
          </Link>
          <Link to="/student/exam-results" className="block">
            <Card className="shadow-sm h-full hover:border-primary/40 transition-colors">
              <CardHeader className="pb-1 pt-3 px-3">
                <CardTitle className="text-[10px] sm:text-xs font-medium text-muted-foreground flex items-center gap-1">
                  <TrendingUp className="w-3.5 h-3.5" /> Results
                </CardTitle>
              </CardHeader>
              <CardContent className="px-3 pb-3">
                {loading ? (
                  <div className="h-7 w-14 animate-pulse rounded bg-muted" />
                ) : (
                  <p className="text-xl sm:text-2xl font-bold">{page.latestpublishedresultpercent}</p>
                )}
                <p className="text-[10px] text-muted-foreground mt-0.5 truncate">
                  {page.latestpublishedseriesname || "Published exams"}
                </p>
              </CardContent>
            </Card>
          </Link>
          <Link to="/student/exams" className="block">
            <Card className="shadow-sm h-full hover:border-primary/40 transition-colors">
              <CardHeader className="pb-1 pt-3 px-3">
                <CardTitle className="text-[10px] sm:text-xs font-medium text-muted-foreground flex items-center gap-1">
                  <ClipboardList className="w-3.5 h-3.5" /> Exams
                </CardTitle>
              </CardHeader>
              <CardContent className="px-3 pb-3">
                {loading ? (
                  <div className="h-7 w-10 animate-pulse rounded bg-muted" />
                ) : (
                  <p className="text-xl sm:text-2xl font-bold">{page.upcomingexamcount}</p>
                )}
                <p className="text-[10px] text-muted-foreground mt-0.5">Upcoming</p>
              </CardContent>
            </Card>
          </Link>
          <Link to="/student/fees" className="block">
            <Card className="shadow-sm h-full hover:border-primary/40 transition-colors">
              <CardHeader className="pb-1 pt-3 px-3">
                <CardTitle className="text-[10px] sm:text-xs font-medium text-muted-foreground flex items-center gap-1">
                  <Wallet className="w-3.5 h-3.5" /> Fees
                </CardTitle>
              </CardHeader>
              <CardContent className="px-3 pb-3">
                <p className="text-sm font-semibold">View fees</p>
                <p className="text-[10px] text-muted-foreground mt-0.5">Summary &amp; dues</p>
              </CardContent>
            </Card>
          </Link>
          <Link to="/student/notifications" className="block">
            <Card className="shadow-sm h-full hover:border-primary/40 transition-colors">
              <CardHeader className="pb-1 pt-3 px-3">
                <CardTitle className="text-[10px] sm:text-xs font-medium text-muted-foreground flex items-center gap-1">
                  <Bell className="w-3.5 h-3.5" /> Notices
                </CardTitle>
              </CardHeader>
              <CardContent className="px-3 pb-3">
                {loading ? (
                  <div className="h-7 w-10 animate-pulse rounded bg-muted" />
                ) : (
                  <p className="text-xl sm:text-2xl font-bold">{page.noticecount}</p>
                )}
                <p className="text-[10px] text-muted-foreground mt-0.5">Recent announcements</p>
              </CardContent>
            </Card>
          </Link>
        </section>

        {page.lowattendancewarning && !loading ? (
          <p className="text-sm text-amber-800 bg-amber-50 border border-amber-200 rounded-xl px-3 py-2">
            Your attendance is below the school threshold. Speak with your class teacher if needed.
          </p>
        ) : null}

        <Card className="shadow-sm">
          <CardHeader className="flex flex-row items-center justify-between pb-2">
            <CardTitle className="text-base font-display">Today&apos;s timetable</CardTitle>
            <Link to="/student/timetable" className="text-xs text-primary inline-flex items-center gap-0.5">
              Full schedule <ChevronRight className="w-3.5 h-3.5" />
            </Link>
          </CardHeader>
          <CardContent className="space-y-2">
            {loading ? (
              <p className="text-sm text-muted-foreground">Loading…</p>
            ) : page.todaytimetable.length === 0 ? (
              <p className="text-sm text-muted-foreground">No classes scheduled for today.</p>
            ) : (
              page.todaytimetable.map((row) => (
                <div
                  key={`${row.periodnumber}-${row.subject}-${row.timelabel}`}
                  className="flex items-center gap-3 rounded-xl border border-border/60 px-3 py-2.5"
                >
                  <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-muted text-xs font-semibold">
                    {row.periodnumber}
                  </div>
                  <div className="min-w-0 flex-1">
                    <p className="font-medium text-sm truncate">{row.subject}</p>
                    <p className="text-xs text-muted-foreground truncate">
                      {row.timelabel || `${row.starttime} – ${row.endtime}`}
                      {row.teachername ? ` · ${row.teachername}` : ""}
                      {row.room ? ` · ${row.room}` : ""}
                    </p>
                  </div>
                  <Badge variant="secondary" className={cn("shrink-0 text-[10px]", slotStatusClass(row.slotstatus))}>
                    {slotStatusLabel(row.slotstatus)}
                  </Badge>
                </div>
              ))
            )}
          </CardContent>
        </Card>

        <Card className="shadow-sm border-primary/20">
          <CardHeader className="flex flex-row items-center justify-between pb-2">
            <CardTitle className="text-base font-display">Homework to complete</CardTitle>
            <Link to="/student/homework" className="text-xs text-primary inline-flex items-center gap-0.5">
              All homework <ChevronRight className="w-3.5 h-3.5" />
            </Link>
          </CardHeader>
          <CardContent className="space-y-2">
            {loading ? (
              <p className="text-sm text-muted-foreground">Loading…</p>
            ) : page.pendinghomework.length === 0 ? (
              <p className="text-sm text-muted-foreground">No pending assignments right now.</p>
            ) : (
              page.pendinghomework.map((hw) => (
                <div key={hw.id || hw.title} className="rounded-xl border border-border/60 px-3 py-2.5">
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <p className="font-medium text-sm">{hw.title}</p>
                      <p className="text-xs text-muted-foreground">
                        {hw.subject}
                        {hw.duedate ? ` · Due ${formatShortDate(hw.duedate)}` : ""}
                        {hw.teachername ? ` · ${hw.teachername}` : ""}
                      </p>
                    </div>
                    {hw.urgency === "overdue" ? (
                      <Badge variant="destructive" className="shrink-0 text-[10px]">
                        Overdue
                      </Badge>
                    ) : hw.urgency === "due_today" ? (
                      <Badge className="shrink-0 text-[10px] bg-amber-500 hover:bg-amber-500">Due today</Badge>
                    ) : null}
                  </div>
                </div>
              ))
            )}
          </CardContent>
        </Card>

        <div className="grid gap-4 lg:grid-cols-2">
          <Card className="shadow-sm">
            <CardHeader className="pb-2">
              <CardTitle className="text-base font-display">Attendance</CardTitle>
            </CardHeader>
            <CardContent className="space-y-3">
              <div className="flex gap-4 text-sm">
                <span>
                  <span className="text-muted-foreground">Present </span>
                  <span className="font-semibold">{loading ? "—" : page.presentdays}</span>
                </span>
                <span>
                  <span className="text-muted-foreground">Absent </span>
                  <span className="font-semibold">{loading ? "—" : page.absentdays}</span>
                </span>
              </div>
              {page.attendanceinsufficientdata && !loading ? (
                <p className="text-xs text-muted-foreground">Fewer than 5 recorded days in this period.</p>
              ) : null}
              <div>
                <p className="text-xs font-medium text-muted-foreground mb-2">Recent days</p>
                <div className="flex flex-wrap gap-1.5">
                  {page.recentattendance.map((d) => (
                    <div
                      key={d.date}
                      className="rounded-lg border border-border/50 px-2 py-1 text-[10px] text-center min-w-[3.25rem]"
                    >
                      <div className="text-muted-foreground">{formatShortDate(d.date)}</div>
                      <div className="font-medium truncate">{d.label}</div>
                    </div>
                  ))}
                </div>
              </div>
              <div>
                <p className="text-xs font-medium text-muted-foreground mb-2">This month</p>
                <div className="grid grid-cols-7 gap-1">
                  {page.attendancecalendar.map((d) => {
                    const dayNum = d.date.slice(-2).replace(/^0/, "");
                    return (
                      <div
                        key={d.date}
                        title={d.label || "No record"}
                        className="flex flex-col items-center gap-0.5 text-[9px] text-muted-foreground"
                      >
                        <span>{dayNum}</span>
                        <span className={cn("h-1.5 w-1.5 rounded-full", calendarDotClass(d.label || d.status))} />
                      </div>
                    );
                  })}
                </div>
              </div>
            </CardContent>
          </Card>

          <Card className="shadow-sm">
            <CardHeader className="flex flex-row items-center justify-between pb-2">
              <CardTitle className="text-base font-display">Latest results</CardTitle>
              <Link to="/student/exam-results" className="text-xs text-primary inline-flex items-center gap-0.5">
                All results <ChevronRight className="w-3.5 h-3.5" />
              </Link>
            </CardHeader>
            <CardContent className="space-y-2">
              {loading ? (
                <p className="text-sm text-muted-foreground">Loading…</p>
              ) : page.latestpublishedresultpercent === "—" ? (
                <p className="text-sm text-muted-foreground">No published results yet.</p>
              ) : (
                <>
                  <p className="text-2xl font-bold">{page.latestpublishedresultpercent}</p>
                  {page.latestpublishedseriesname ? (
                    <p className="text-xs text-muted-foreground">{page.latestpublishedseriesname}</p>
                  ) : null}
                  {resultTrend ? <p className="text-xs text-muted-foreground">Trend: {resultTrend}</p> : null}
                  <ul className="space-y-1 pt-1">
                    {page.latestresultsubjects.map((s) => (
                      <li key={s.subjectname} className="flex justify-between text-sm">
                        <span className="truncate">{s.subjectname}</span>
                        <span className="font-medium shrink-0 ml-2">
                          {s.marksobtained}/{s.maxmarks}
                        </span>
                      </li>
                    ))}
                  </ul>
                </>
              )}
              {page.upcomingexams.length > 0 ? (
                <div className="pt-2 border-t border-border/60">
                  <p className="text-xs font-medium text-muted-foreground mb-1">Upcoming exams</p>
                  {page.upcomingexams.slice(0, 2).map((ex) => (
                    <p key={`${ex.examdate}-${ex.subjectname}`} className="text-xs">
                      {ex.subjectname || "Exam"}
                      {ex.seriesname ? ` (${ex.seriesname})` : ""} · {formatShortDate(ex.examdate)} {ex.starttime}
                    </p>
                  ))}
                </div>
              ) : null}
            </CardContent>
          </Card>
        </div>

        <div className="grid gap-4 lg:grid-cols-2">
          <Card className="shadow-sm">
            <CardHeader className="flex flex-row items-center justify-between pb-2">
              <CardTitle className="text-base font-display">Announcements</CardTitle>
              <Link to="/student/notifications" className="text-xs text-primary inline-flex items-center gap-0.5">
                View all <ChevronRight className="w-3.5 h-3.5" />
              </Link>
            </CardHeader>
            <CardContent className="space-y-3">
              {page.notices.length === 0 && !loading ? (
                <p className="text-sm text-muted-foreground">No announcements right now.</p>
              ) : (
                page.notices.map((n) => (
                  <div key={n.id || n.title} className="border-l-2 border-primary/40 pl-3">
                    <p className="text-sm font-medium">{n.title}</p>
                    {n.bodypreview ? (
                      <p className="text-xs text-muted-foreground line-clamp-2">{n.bodypreview}</p>
                    ) : null}
                  </div>
                ))
              )}
            </CardContent>
          </Card>

          <Card className="shadow-sm">
            <CardHeader className="flex flex-row items-center justify-between pb-2">
              <CardTitle className="text-base font-display flex items-center gap-1.5">
                <CalendarDays className="w-4 h-4" /> {termsMap.calendarLabel}
              </CardTitle>
              <Link to="/student/notifications" className="text-xs text-primary inline-flex items-center gap-0.5">
                Calendar <ChevronRight className="w-3.5 h-3.5" />
              </Link>
            </CardHeader>
            <CardContent className="space-y-2">
              {page.calendarevents.length === 0 && !loading ? (
                <p className="text-sm text-muted-foreground">No special dates in the next few weeks.</p>
              ) : (
                page.calendarevents.map((ev) => (
                  <div key={`${ev.date}-${ev.title}`} className="flex justify-between gap-2 text-sm">
                    <span className="font-medium truncate">{ev.title}</span>
                    <span className="text-xs text-muted-foreground shrink-0">{formatShortDate(ev.date)}</span>
                  </div>
                ))
              )}
            </CardContent>
          </Card>
        </div>
      </div>
    </DashboardLayout>
  );
}
