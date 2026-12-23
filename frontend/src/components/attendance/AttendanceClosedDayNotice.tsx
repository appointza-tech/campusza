import { useEffect, useState } from "react";
import { schoolCalendarService } from "@/services/school-calendar.service";
import { termService } from "@/services/term.service";
import { resolveSchoolCalendarDay } from "@/utils/school-calendar-resolve";
import { isDateInRange } from "@/utils/date";

type Props = {
  date: string;
};

/** Warns when the selected attendance date is a closed or half day on the school calendar. */
export function AttendanceClosedDayNotice({ date }: Props) {
  const [message, setMessage] = useState("");

  useEffect(() => {
    const ymd = date.slice(0, 10);
    if (!ymd) {
      setMessage("");
      return;
    }
    let cancelled = false;
    void (async () => {
      try {
        const terms = await termService.getAll({ allYears: true });
        const term =
          terms.find((t) => t.startDate && t.endDate && isDateInRange(ymd, t.startDate, t.endDate)) ??
          terms.find((t) => t.status === "active") ??
          null;
        if (!term?.id) {
          if (!cancelled) setMessage("");
          return;
        }
        const page = await schoolCalendarService.getPage(term.id);
        const resolved = resolveSchoolCalendarDay(ymd, term, page.weeklyRules, page.dayOverrides);
        if (cancelled) return;
        if (resolved.type === "closed") {
          setMessage(
            resolved.reason
              ? `This date is a closed day (${resolved.reason}). Attendance can still be saved if the school is open for a special session.`
              : "This date is a closed day on the school calendar. Attendance can still be saved if the school is open for a special session."
          );
        } else if (resolved.type === "half_day") {
          setMessage(
            resolved.reason
              ? `This date is a half day (${resolved.reason}).`
              : "This date is a half day on the school calendar."
          );
        } else {
          setMessage("");
        }
      } catch {
        if (!cancelled) setMessage("");
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [date]);

  if (!message) return null;
  return (
    <p className="text-sm text-amber-800 bg-amber-50 border border-amber-200 rounded-lg px-4 py-3">
      {message}
    </p>
  );
}
