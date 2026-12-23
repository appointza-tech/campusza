using Campusza.Models;
using Campusza.Models.Campusza;
using Campusza.Utils;
using System.Data.Common;
using System.Globalization;

namespace Campusza.Services.Campusza
{
    public class PageService
    {
        private static readonly string[] Weekdays =
        {
            "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"
        };

        /// <summary>
        /// Working weekdays for timetable grids, following the school calendar: Sunday is off by default and a
        /// weekly rule of 'closed' removes a day, while a 'half_day' rule keeps (or adds back) a day. Days that
        /// already have periods are always kept so no scheduled class is hidden. Falls back to Monday-Saturday
        /// when no calendar is configured (or the calendar tables are missing).
        /// </summary>
        private async Task<List<string>> ResolveWorkingWeekdaysAsync(string orgId, DateTime onDate, IEnumerable<string?> daysWithPeriods)
        {
            // index 0 = Sunday, matching school_calendar_weekly_rules.weekday
            var dayNames = new[] { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
            var open = new bool[7] { false, true, true, true, true, true, true };
            try
            {
                using IDb db = await dbprovider.GetDb();
                await db.Connect();
                var cmd = db.GetCommand(@"
                    SELECT r.weekday, r.day_type
                    FROM school_calendar_weekly_rules r
                    WHERE r.organization_id = @organization_id AND r.is_active = true
                      AND r.term_id = (
                        SELECT t.id FROM terms t
                        WHERE t.organization_id = @organization_id AND t.is_active = true
                        ORDER BY (t.start_date <= @on_date AND (t.end_date IS NULL OR t.end_date >= @on_date)) DESC,
                                 (t.status = 'active') DESC,
                                 t.start_date DESC
                        LIMIT 1)");
                db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId ?? "";
                db.AddParameter(cmd, "on_date", DbTypes.Types.Date).Value = onDate.Date;
                using var reader = await db.Execute(cmd);
                while (await reader.ReadAsync())
                {
                    var wd = reader["weekday"] == DBNull.Value ? -1 : Convert.ToInt32(reader["weekday"]);
                    if (wd < 0 || wd > 6) continue;
                    var type = (reader["day_type"]?.ToString() ?? "").Trim().ToLowerInvariant();
                    open[wd] = type == "half_day" || type == "open";
                }
            }
            catch (Exception)
            {
                // Calendar not configured on this database: keep the Monday-Saturday default.
            }

            var used = new HashSet<string>(
                (daysWithPeriods ?? Enumerable.Empty<string?>()).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!.Trim()),
                StringComparer.OrdinalIgnoreCase);
            var result = Weekdays
                .Where(day => open[Array.IndexOf(dayNames, day)] || used.Contains(day))
                .ToList();
            return result.Count > 0 ? result : Weekdays.Take(6).ToList();
        }

        private static readonly string[] DefaultTimeSlots =
        {
            "8:00 AM", "9:00 AM", "10:00 AM", "11:00 AM", "12:00 PM",
            "1:00 PM", "2:00 PM", "3:00 PM", "4:00 PM", "5:00 PM"
        };

        private static readonly string[] ScheduleColors = { "primary", "secondary", "accent", "purple" };

        private static readonly string[] RequiredOnboardingCategories =
        {
            "academic_year", "grade", "class_section", "subject", "department"
        };

        private readonly IDbProvider dbprovider;
        private readonly RequestState requeststate;
        private readonly ClassService classService;
        private readonly StaffService staffService;
        private readonly StudentService studentService;
        private readonly StudentEnrollmentService studentEnrollmentService;
        private readonly StaffScheduleService staffScheduleService;
        private readonly ReferenceValueService referenceValueService;
        private readonly TermService termService;
        private readonly AttendanceService attendanceService;
        private readonly DashboardService dashboardService;
        private readonly StaffLeaveService staffLeaveService;
        private readonly StaffReplacementService staffReplacementService;
        private readonly GradePeriodService gradePeriodService;
        private readonly AdmissionNumberService admissionNumberService;
        private readonly OrganizationIdResolver organizationIdResolver;
        private readonly ExamSeriesService examSeriesService;
        private readonly ExamSessionService examSessionService;
        private readonly ExamOrganizationTimeService examOrganizationTimeService;
        private readonly DashboardInsightService dashboardInsightService;
        private readonly ParentAccessGuard parentAccessGuard;

        public PageService(
            IDbProvider dbprovider,
            RequestState requeststate,
            ClassService classService,
            StaffService staffService,
            StudentService studentService,
            StudentEnrollmentService studentEnrollmentService,
            StaffScheduleService staffScheduleService,
            ReferenceValueService referenceValueService,
            TermService termService,
            AttendanceService attendanceService,
            DashboardService dashboardService,
            StaffLeaveService staffLeaveService,
            StaffReplacementService staffReplacementService,
            GradePeriodService gradePeriodService,
            AdmissionNumberService admissionNumberService,
            OrganizationIdResolver organizationIdResolver,
            ExamSeriesService examSeriesService,
            ExamSessionService examSessionService,
            ExamOrganizationTimeService examOrganizationTimeService,
            DashboardInsightService dashboardInsightService,
            ParentAccessGuard parentAccessGuard)
        {
            this.dbprovider = dbprovider;
            this.requeststate = requeststate;
            this.classService = classService;
            this.staffService = staffService;
            this.studentService = studentService;
            this.studentEnrollmentService = studentEnrollmentService;
            this.staffScheduleService = staffScheduleService;
            this.referenceValueService = referenceValueService;
            this.termService = termService;
            this.attendanceService = attendanceService;
            this.dashboardService = dashboardService;
            this.staffLeaveService = staffLeaveService;
            this.staffReplacementService = staffReplacementService;
            this.gradePeriodService = gradePeriodService;
            this.admissionNumberService = admissionNumberService;
            this.organizationIdResolver = organizationIdResolver;
            this.examSeriesService = examSeriesService;
            this.examSessionService = examSessionService;
            this.examOrganizationTimeService = examOrganizationTimeService;
            this.dashboardInsightService = dashboardInsightService;
            this.parentAccessGuard = parentAccessGuard;
        }

        public async Task<StaffDashboardPageRes> GetStaffDashboardPage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);
            var staffId = await staffService.ResolveStaffIdAsync(orgId, req.staffid, req.email);

            var assignedClasses = await classService.GetTeachingClassesForStaff(new ClassAssignedToStaffReq
            {
                organizationid = orgId,
                staffid = staffId,
            });

            var allSchedules = await staffScheduleService.Select(new StaffScheduleSelectReq
            {
                organizationid = orgId,
                staffid = staffId,
            });

            var (schedules, classById) = FilterSchedulesForStaff(assignedClasses, allSchedules);

            DateTime localToday;
            DateTime now;
            using (IDb dbToday = await dbprovider.GetDb())
            {
                await dbToday.Connect();
                localToday = await dashboardInsightService.GetOrgLocalTodayAsync(dbToday, orgId);
                var tz = await examOrganizationTimeService.GetOrganizationTimeZoneAsync(dbToday, orgId);
                now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
            }

            var todayKey = NormalizeWeekday(DashboardInsightService.LocalWeekdayName(localToday));
            var todaySchedules = schedules
                .Where(s => string.Equals(NormalizeWeekday(s.day), todayKey, StringComparison.OrdinalIgnoreCase))
                .OrderBy(s => s.starttime)
                .ToList();

            var todayClasses = todaySchedules.Select(slot =>
            {
                classById.TryGetValue(slot.classid ?? "", out var cls);
                var status = ResolveClassSlotStatus(now, slot.starttime, slot.endtime);
                return new StaffTodayClassItem
                {
                    subject = slot.subject ?? "Lesson",
                    classname = cls?.name ?? slot.classname ?? "Class",
                    time = FormatTimeRange(FormatTimeSpan(slot.starttime), FormatTimeSpan(slot.endtime)),
                    status = status,
                };
            }).ToList();

            var assignedClassIds = classById.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var enrollments = await GetCurrentEnrollmentsForClasses(orgId, assignedClassIds);
            var totalStudents = enrollments
                .Select(e => e.studentid)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .LongCount();

            var classesToday = todaySchedules.Count;
            var classByIdDict = classById;
            var attendanceProgress = await dashboardInsightService.GetClassAttendanceProgressAsync(
                orgId, todaySchedules, classByIdDict, localToday);
            var attendanceMarked = $"{attendanceProgress.completedclasses}/{attendanceProgress.totalclasses}";
            var nextClassIn = BuildNextClassIn(now, schedules);

            var lowAtt = new List<DashboardStudentRiskRow>();
            var academicWeak = new List<DashboardStudentRiskRow>();
            long homeworkCount = 0;
            long marksCount = 0;
            List<DashboardPendingMarkRow> marksList = new();
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                var lowResult = await dashboardInsightService.GetLowAttendanceStudentsAsync(
                    db, orgId, localToday, assignedClassIds, DashboardRules.DefaultListLimit);
                lowAtt = lowResult.lowList;

                academicWeak = await dashboardInsightService.GetAcademicallyWeakStudentsAsync(
                    db, orgId, assignedClassIds, DashboardRules.DefaultListLimit);

                homeworkCount = await dashboardInsightService.GetHomeworkFollowUpCountAsync(
                    db, orgId, staffId, assignedClassIds, localToday);

                var marksPending = await dashboardInsightService.GetDraftMarksPendingAsync(
                    db, orgId, assignedClassIds, DashboardRules.DefaultListLimit);
                marksCount = marksPending.count;
                marksList = marksPending.list;
            }

            var attention = DashboardInsightService.MergeStudentsNeedingAttention(
                lowAtt, academicWeak, DashboardRules.DefaultListLimit);

            var leaveSummary = await dashboardInsightService.GetStaffLeaveSummaryAsync(orgId, staffId, localToday);

            return new StaffDashboardPageRes
            {
                totalstudents = totalStudents,
                classestoday = classesToday,
                attendancemarked = attendanceMarked,
                nextclassin = nextClassIn,
                todayclasses = todayClasses,
                attendancependingcount = attendanceProgress.pendingclasses.Count,
                attendancependingclasses = attendanceProgress.pendingclasses,
                homeworkfollowupcount = homeworkCount,
                marksentrypendingcount = marksCount,
                marksentrypending = marksList,
                studentsneedingattention = attention,
                leave = leaveSummary,
            };
        }

        public async Task<AdminDashboardPageRes> GetAdminDashboardPage(PageReq req)
        {
            var orgId = await organizationIdResolver.ResolveAsync(req?.organizationid, req?.email ?? "");
            if (string.IsNullOrWhiteSpace(orgId))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Organization ID is required.");
            return await dashboardService.GetAdminDashboardPage(new AdminDashboardPageReq
            {
                organizationid = orgId,
            });
        }

        public Task<PlatformDashboardPageRes> GetPlatformDashboardPage(PageReq req) =>
            dashboardService.GetPlatformDashboardPage(req.email ?? "");

        public Task<PlatformStudentPricingConfig> SavePlatformStudentPricing(PlatformStudentPricingSaveReq req) =>
            dashboardService.SavePlatformStudentPricing(req ?? new PlatformStudentPricingSaveReq());

        public async Task<StaffClassesPageRes> GetStaffClassesPage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);
            var staffId = await staffService.ResolveStaffIdAsync(orgId, req.staffid, req.email);

            var assignedClasses = await classService.GetTeachingClassesForStaff(new ClassAssignedToStaffReq
            {
                organizationid = orgId,
                staffid = staffId,
            });

            var schedules = await staffScheduleService.Select(new StaffScheduleSelectReq
            {
                organizationid = orgId,
                staffid = staffId,
            });

            var assignedClassIds = assignedClasses
                .Select(c => c.id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var scheduleClassIds = schedules
                .Select(s => s.classid)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var allOrgClasses = await classService.Select(new ClassSelectReq { organizationid = orgId });
            var visibleClasses = allOrgClasses
                .Where(c =>
                    !string.IsNullOrWhiteSpace(c.id)
                    && (assignedClassIds.Contains(c.id) || scheduleClassIds.Contains(c.id)))
                .OrderBy(c => c.name ?? "", StringComparer.OrdinalIgnoreCase)
                .ToList();

            var enrollments = await GetCurrentEnrollmentsForClasses(
                orgId,
                visibleClasses.Select(c => c.id).ToHashSet(StringComparer.OrdinalIgnoreCase));
            var studentsByClass = enrollments
                .GroupBy(e => e.classid ?? "", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            var roomNames = await LoadSchoolRoomNameMapAsync(orgId);

            var cards = assignedClasses.Select(cls =>
            {
                var classSchedules = schedules
                    .Where(s => string.Equals(s.classid, cls.id, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                var subjects = classSchedules
                    .Select(s => s.subject)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase);
                var scheduleDays = classSchedules
                    .Select(s => s.day)
                    .Where(d => !string.IsNullOrWhiteSpace(d))
                    .Distinct(StringComparer.OrdinalIgnoreCase);
                var firstTimeRange = classSchedules.FirstOrDefault() is { } first
                    ? FormatTimeRange(FormatTimeSpan(first.starttime), FormatTimeSpan(first.endtime))
                    : "";

                return new StaffClassCardItem
                {
                    id = cls.id ?? "",
                    name = cls.name ?? "",
                    subject = string.Join(", ", subjects).Trim().Length > 0 ? string.Join(", ", subjects) : "N/A",
                    students = studentsByClass.TryGetValue(cls.id ?? "", out var count) ? count : 0,
                    room = FormatScheduleRoomDisplay(cls.room, roomNames),
                    schedule = scheduleDays.Any()
                        ? $"{string.Join(", ", scheduleDays)}{(string.IsNullOrWhiteSpace(firstTimeRange) ? "" : $" - {firstTimeRange}")}"
                        : "N/A",
                };
            }).ToList();

            var totalMinutes = schedules.Sum(s => Math.Max(0, (s.endtime - s.starttime).TotalMinutes));
            var totalStudents = cards.Sum(c => c.students);

            return new StaffClassesPageRes
            {
                totalstudents = totalStudents,
                totalhours = (long)Math.Round(totalMinutes / 60.0, MidpointRounding.AwayFromZero),
                classes = cards,
            };
        }

        public async Task<StaffStudentsPageRes> GetStaffStudentsPage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);
            var staffId = await staffService.ResolveStaffIdAsync(orgId, req.staffid, req.email);

            var assignedClasses = await classService.GetTeachingClassesForStaff(new ClassAssignedToStaffReq
            {
                organizationid = orgId,
                staffid = staffId,
            });

            var assignedClassIds = assignedClasses
                .Select(c => c.id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var refs = MapReferenceValues(await referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
            }));

            var allEnrollments = await studentEnrollmentService.SelectWithProfile(new StudentEnrollmentSelectReq
            {
                organizationid = orgId,
                iscurrent = true,
            });

            var students = allEnrollments
                .Where(e => assignedClassIds.Contains(e.classid ?? ""))
                .GroupBy(e => e.enrollmentid ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .Select(e => new StaffStudentRowItem
                {
                    enrollmentid = e.enrollmentid,
                    studentid = e.studentid,
                    admissionnumber = e.admissionnumber,
                    firstname = e.firstname,
                    lastname = e.lastname,
                    fullname = e.fullname,
                    email = e.email,
                    phone = e.phone,
                    academicyear = e.academicyear,
                    classid = e.classid,
                    classname = e.classname,
                    grade = e.grade,
                    section = e.section,
                    rollnumber = e.rollnumber,
                    enrollmentstatus = e.enrollmentstatus,
                    status = e.status,
                    iscurrent = e.iscurrent,
                    studentstatus = e.studentstatus,
                    admissiondate = e.admissiondate,
                    joineddate = e.joineddate,
                    displayname = ResolveDisplayName(e.firstname, e.lastname, e.fullname, e.email),
                })
                .ToList();

            var classOptions = assignedClasses.Select(c => new StaffClassOptionItem
            {
                id = c.id ?? "",
                name = c.name ?? "",
                grade = ResolveRefName(refs, "grade", c.grade) is var gradeName && !string.IsNullOrWhiteSpace(gradeName)
                    ? gradeName
                    : c.grade ?? "",
                section = ResolveRefName(refs, "class_section", c.section) is var sectionName && !string.IsNullOrWhiteSpace(sectionName)
                    ? sectionName
                    : c.section ?? "",
                academicyear = ResolveRefName(refs, "academic_year", c.academicyear) is var yearName && !string.IsNullOrWhiteSpace(yearName)
                    ? yearName
                    : c.academicyear ?? "",
            }).ToList();

            return new StaffStudentsPageRes
            {
                staffid = staffId,
                students = students,
                classes = classOptions,
                referencevalues = refs,
                academicyears = assignedClasses
                    .Select(c => c.academicyear)
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(v => v, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                sections = assignedClasses
                    .Select(c => c.section)
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(v => v, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
            };
        }

        public async Task<StaffSchedulePageRes> GetStaffSchedulePage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);
            var staffId = await staffService.ResolveStaffIdAsync(orgId, req.staffid, req.email);

            var schedules = await staffScheduleService.Select(new StaffScheduleSelectReq
            {
                organizationid = orgId,
                staffid = staffId,
            });

            var leaves = await staffLeaveService.Select(new StaffLeaveSelectReq
            {
                organizationid = orgId,
                staffid = staffId,
            });

            var replacements = await staffReplacementService.Select(new StaffReplacementSelectReq
            {
                organizationid = orgId,
            });

            var classes = await classService.Select(new ClassSelectReq { organizationid = orgId });
            var classById = classes.ToDictionary(
                c => c.id ?? "",
                c => c,
                StringComparer.OrdinalIgnoreCase);

            var timeSlots = new List<string>();

            string ResolveTimeSlot(StaffSchedule schedule)
            {
                return ResolveScheduleGridTimeSlot(timeSlots, schedule.starttime, schedule.endtime);
            }

            var now = DateTime.Now;
            var selectedDate = ParsePageDate(req.date, now.Date);
            var viewDay = NormalizeWeekday(selectedDate.ToString("dddd", CultureInfo.InvariantCulture));
            var selectedYmd = selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            var onLeaveForDate = leaves.FirstOrDefault(l =>
                string.Equals(l.status, "approved", StringComparison.OrdinalIgnoreCase) &&
                l.isactive &&
                selectedDate >= l.startdate.Date &&
                selectedDate <= l.enddate.Date);

            var dateReplacements = replacements
                .Where(r =>
                    r.isactive &&
                    string.Equals(r.status, "active", StringComparison.OrdinalIgnoreCase) &&
                    DatesEqual(r.date, selectedDate))
                .ToList();

            var replacementByScheduleId = dateReplacements
                .GroupBy(r => r.scheduleid ?? "", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var substituteReplacements = dateReplacements
                .Where(r => string.Equals(r.replacementteacherid, staffId, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var substituteSchedulesById = new Dictionary<string, StaffSchedule>(StringComparer.OrdinalIgnoreCase);
            // Look the substitute periods up in parallel (each lookup uses its own pooled connection).
            var substituteIds = substituteReplacements
                .Select(r => r.scheduleid ?? "")
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var substituteLookups = await BoundedParallel.MapAsync(substituteIds, async id =>
                (await staffScheduleService.Select(new StaffScheduleSelectReq { id = id, organizationid = orgId })).FirstOrDefault());
            foreach (var schedule in substituteLookups)
            {
                var scheduleId = schedule?.id ?? "";
                if (schedule == null || string.IsNullOrWhiteSpace(scheduleId) ||
                    substituteSchedulesById.ContainsKey(scheduleId))
                    continue;

                if (schedule == null)
                    continue;
                if (!string.Equals(NormalizeWeekday(schedule.day), viewDay, StringComparison.OrdinalIgnoreCase))
                    continue;

                substituteSchedulesById[scheduleId] = schedule;
            }

            var schedulesForTimeSlots = schedules
                .Concat(substituteSchedulesById.Values)
                .GroupBy(s => s.id ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();

            timeSlots = await BuildStaffScheduleTimeSlots(orgId, schedulesForTimeSlots, classById);
            var roomNames = await LoadSchoolRoomNameMapAsync(orgId);

            // Weekly template grid (default timetable — unchanged by date)
            var cells = new List<StaffScheduleGridCell>();
            foreach (var schedule in schedules)
            {
                var day = NormalizeWeekday(schedule.day);
                if (string.IsNullOrWhiteSpace(day))
                    continue;

                var slot = ResolveTimeSlot(schedule);
                if (string.IsNullOrWhiteSpace(slot))
                    continue;

                var isViewDay = string.Equals(day, viewDay, StringComparison.OrdinalIgnoreCase);
                cells.Add(new StaffScheduleGridCell
                {
                    scheduleid = schedule.id ?? "",
                    day = day,
                    timeslot = slot,
                    subject = string.IsNullOrWhiteSpace(schedule.subject) ? "Lesson" : schedule.subject,
                    classname = schedule.classname ?? "N/A",
                    room = FormatScheduleRoomDisplay(schedule.room, roomNames),
                    color = ResolveScheduleColor(schedule.classid),
                    istoday = isViewDay,
                    itemtype = "regular",
                });
            }

            // Effective timetable for the selected date (default + leave + substitute)
            var todayItems = new List<StaffScheduleTodayItem>();

            foreach (var schedule in schedules
                .Where(s => string.Equals(NormalizeWeekday(s.day), viewDay, StringComparison.OrdinalIgnoreCase))
                .OrderBy(s => s.starttime))
            {
                replacementByScheduleId.TryGetValue(schedule.id ?? "", out var replacement);

                var itemType = "regular";
                var replacementTeacher = "";
                var note = "";

                if (replacement != null)
                {
                    itemType = "covered";
                    replacementTeacher = replacement.replacementteachername ?? "";
                    note = string.IsNullOrWhiteSpace(replacementTeacher)
                        ? "Substitute assigned"
                        : $"Covered by {replacementTeacher}";
                }
                else if (onLeaveForDate != null)
                {
                    itemType = "on_leave";
                    note = $"{onLeaveForDate.leavetype} leave — awaiting substitute";
                }

                var coveredSubject = replacement != null && !string.IsNullOrWhiteSpace(replacement.subject)
                    ? replacement.subject
                    : null;
                todayItems.Add(BuildStaffScheduleTodayItem(
                    schedule,
                    timeSlots,
                    selectedDate,
                    now,
                    itemType,
                    replacementTeacher,
                    "",
                    onLeaveForDate?.leavetype ?? "",
                    note,
                    roomNames,
                    coveredSubject));
            }

            var todayItemScheduleIds = todayItems
                .Select(t => t.scheduleid ?? "")
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var replacement in substituteReplacements)
            {
                var scheduleId = replacement.scheduleid ?? "";
                if (string.IsNullOrWhiteSpace(scheduleId) ||
                    !substituteSchedulesById.TryGetValue(scheduleId, out var schedule) ||
                    todayItemScheduleIds.Contains(scheduleId))
                    continue;

                var originalTeacher = replacement.originalteachername ?? schedule.staffname ?? "Teacher";
                var substituteSubject = string.IsNullOrWhiteSpace(replacement.subject) ? null : replacement.subject;
                todayItems.Add(BuildStaffScheduleTodayItem(
                    schedule,
                    timeSlots,
                    selectedDate,
                    now,
                    "substitute",
                    "",
                    originalTeacher,
                    "",
                    $"Substitute for {originalTeacher}",
                    roomNames,
                    substituteSubject));
                todayItemScheduleIds.Add(scheduleId);
            }

            todayItems = todayItems
                .OrderBy(i => i.sortorder)
                .ThenBy(i => i.time, StringComparer.OrdinalIgnoreCase)
                .ToList();

            MergeStaffScheduleDateOverlays(cells, todayItems, viewDay);

            return new StaffSchedulePageRes
            {
                date = selectedYmd,
                todayday = viewDay,
                onleavetoday = onLeaveForDate != null,
                leavetype = onLeaveForDate?.leavetype ?? "",
                weekdays = await ResolveWorkingWeekdaysAsync(orgId, selectedDate, cells.Select(c => c.day)),
                timeslots = timeSlots,
                cells = cells,
                todayitems = todayItems,
            };
        }

        public async Task<StudentTimetablePageRes> GetStudentTimetablePage(StudentTimetablePageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);
            var studentId = req.studentid?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(studentId))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Student ID is required.");

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await parentAccessGuard.EnforceStudentSelfServiceReadAsync(db, req.email, orgId, studentId);
            }

            return await GetStudentTimetableForAuthorizedOrgAsync(orgId, studentId, req.date);
        }

        internal async Task<StudentTimetablePageRes> GetStudentTimetableForAuthorizedOrgAsync(
            string orgId,
            string studentId,
            string? requestedDate)
        {
            var enrollmentRows = await studentEnrollmentService.SelectWithProfile(new StudentEnrollmentSelectReq
            {
                organizationid = orgId,
                studentid = studentId,
                iscurrent = true,
            });
            var enrollment = enrollmentRows.FirstOrDefault();

            var selectedDate = ParsePageDate(requestedDate, DateTime.Now.Date);
            var viewDay = NormalizeWeekday(selectedDate.ToString("dddd", CultureInfo.InvariantCulture));
            var selectedYmd = selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            if (enrollment == null || string.IsNullOrWhiteSpace(enrollment.classid))
            {
                return new StudentTimetablePageRes
                {
                    studentid = studentId,
                    date = selectedYmd,
                    todayday = viewDay,
                    weekdays = await ResolveWorkingWeekdaysAsync(orgId, selectedDate, Array.Empty<string>()),
                    timeslots = DefaultTimeSlots.ToList(),
                };
            }

            var classId = enrollment.classid ?? "";
            var schedules = await staffScheduleService.Select(new StaffScheduleSelectReq
            {
                organizationid = orgId,
                classid = classId,
            });

            var classes = await classService.Select(new ClassSelectReq { organizationid = orgId });
            var classById = classes.ToDictionary(
                c => c.id ?? "",
                c => c,
                StringComparer.OrdinalIgnoreCase);

            var timeSlots = await BuildStaffScheduleTimeSlots(orgId, schedules, classById);
            var roomNames = await LoadSchoolRoomNameMapAsync(orgId);

            var replacements = await staffReplacementService.Select(new StaffReplacementSelectReq
            {
                organizationid = orgId,
            });
            var dateReplacements = replacements
                .Where(r =>
                    r.isactive &&
                    string.Equals(r.status, "active", StringComparison.OrdinalIgnoreCase) &&
                    DatesEqual(r.date, selectedDate))
                .ToList();
            var replacementByScheduleId = dateReplacements
                .GroupBy(r => r.scheduleid ?? "", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var leaves = await staffLeaveService.Select(new StaffLeaveSelectReq
            {
                organizationid = orgId,
                status = "approved",
            });

            var cells = new List<StudentTimetableGridCell>();
            foreach (var schedule in schedules)
            {
                var day = NormalizeWeekday(schedule.day);
                if (string.IsNullOrWhiteSpace(day))
                    continue;

                var slot = ResolveScheduleGridTimeSlot(timeSlots, schedule.starttime, schedule.endtime);
                if (string.IsNullOrWhiteSpace(slot))
                    continue;

                cells.Add(new StudentTimetableGridCell
                {
                    scheduleid = schedule.id ?? "",
                    day = day,
                    timeslot = slot,
                    time = FormatDisplayTimeRange(schedule.starttime, schedule.endtime),
                    subject = string.IsNullOrWhiteSpace(schedule.subject) ? "Lesson" : schedule.subject,
                    staffname = schedule.staffname ?? "",
                    room = FormatScheduleRoomDisplay(schedule.room, roomNames),
                    istoday = string.Equals(day, viewDay, StringComparison.OrdinalIgnoreCase),
                    itemtype = "regular",
                });
            }

            var todayItems = new List<StudentTimetableTodayItem>();
            foreach (var schedule in schedules
                .Where(s => string.Equals(NormalizeWeekday(s.day), viewDay, StringComparison.OrdinalIgnoreCase))
                .OrderBy(s => s.starttime))
            {
                replacementByScheduleId.TryGetValue(schedule.id ?? "", out var replacement);
                var leave = FindApprovedLeaveForDate(leaves, schedule.staffid, selectedDate);

                var itemType = "regular";
                var staffName = schedule.staffname ?? "";
                var replacementTeacher = "";
                var originalTeacher = "";
                var leaveType = "";
                var note = "";
                var subject = string.IsNullOrWhiteSpace(schedule.subject) ? "Lesson" : schedule.subject;

                if (replacement != null)
                {
                    itemType = "covered";
                    replacementTeacher = replacement.replacementteachername ?? "";
                    originalTeacher = replacement.originalteachername ?? schedule.staffname ?? "";
                    staffName = string.IsNullOrWhiteSpace(replacementTeacher) ? staffName : replacementTeacher;
                    if (!string.IsNullOrWhiteSpace(replacement.subject))
                        subject = replacement.subject!;
                    note = string.IsNullOrWhiteSpace(replacementTeacher)
                        ? "Substitute assigned"
                        : $"Covered by {replacementTeacher}";
                }
                else if (leave != null)
                {
                    itemType = "on_leave";
                    leaveType = leave.leavetype ?? "";
                    note = $"{leave.leavetype} leave — substitute may be assigned";
                }

                todayItems.Add(new StudentTimetableTodayItem
                {
                    scheduleid = schedule.id ?? "",
                    subject = subject,
                    staffname = staffName,
                    room = FormatScheduleRoomDisplay(schedule.room, roomNames),
                    timeslot = ResolveScheduleGridTimeSlot(timeSlots, schedule.starttime, schedule.endtime),
                    time = FormatDisplayTimeRange(schedule.starttime, schedule.endtime),
                    itemtype = itemType,
                    replacementteachername = replacementTeacher,
                    originalteachername = originalTeacher,
                    leavetype = leaveType,
                    note = note,
                    status = ResolveSlotStatusForDate(selectedDate, DateTime.Now, schedule.starttime, schedule.endtime),
                    sortorder = (int)schedule.starttime.TotalMinutes,
                });
            }

            todayItems = todayItems
                .OrderBy(i => i.sortorder)
                .ThenBy(i => i.time, StringComparer.OrdinalIgnoreCase)
                .ToList();

            MergeStudentTimetableDateOverlays(cells, todayItems, viewDay);

            var studentName = enrollment.fullname?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(studentName))
                studentName = $"{enrollment.firstname} {enrollment.lastname}".Trim();

            return new StudentTimetablePageRes
            {
                studentid = studentId,
                studentname = studentName,
                classid = classId,
                classname = enrollment.classname ?? "",
                grade = enrollment.grade ?? "",
                section = enrollment.section ?? "",
                date = selectedYmd,
                todayday = viewDay,
                weekdays = await ResolveWorkingWeekdaysAsync(orgId, selectedDate, cells.Select(c => c.day)),
                timeslots = timeSlots,
                cells = cells,
                todayitems = todayItems,
            };
        }

        private static StaffLeave? FindApprovedLeaveForDate(List<StaffLeave> leaves, string staffId, DateTime date)
        {
            if (string.IsNullOrWhiteSpace(staffId))
                return null;

            return leaves.FirstOrDefault(l =>
                l.isactive &&
                string.Equals(l.staffid, staffId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(l.status, "approved", StringComparison.OrdinalIgnoreCase) &&
                date.Date >= l.startdate.Date &&
                date.Date <= l.enddate.Date);
        }

        private static void MergeStudentTimetableDateOverlays(
            List<StudentTimetableGridCell> cells,
            List<StudentTimetableTodayItem> todayItems,
            string viewDay)
        {
            foreach (var item in todayItems)
            {
                var scheduleId = item.scheduleid ?? "";
                var existing = cells.FirstOrDefault(c =>
                    string.Equals(c.day, viewDay, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(scheduleId) &&
                    string.Equals(c.scheduleid, scheduleId, StringComparison.OrdinalIgnoreCase));

                if (existing == null)
                    continue;

                existing.itemtype = item.itemtype;
                existing.subject = item.subject;
                existing.staffname = item.staffname;
                existing.replacementteachername = item.replacementteachername;
                existing.originalteachername = item.originalteachername;
                existing.note = item.note;
                existing.istoday = true;
            }
        }

        private static void MergeStaffScheduleDateOverlays(
            List<StaffScheduleGridCell> cells,
            List<StaffScheduleTodayItem> todayItems,
            string viewDay)
        {
            foreach (var item in todayItems)
            {
                var slot = item.timeslot;
                if (string.IsNullOrWhiteSpace(slot))
                    continue;

                var scheduleId = item.scheduleid ?? "";
                var existing = cells.FirstOrDefault(c =>
                    string.Equals(c.day, viewDay, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(scheduleId) &&
                    string.Equals(c.scheduleid, scheduleId, StringComparison.OrdinalIgnoreCase));

                if (existing != null)
                {
                    ApplyStaffScheduleOverlayToCell(existing, item);
                    continue;
                }

                if (!string.Equals(item.itemtype, "substitute", StringComparison.OrdinalIgnoreCase))
                    continue;

                var slotOccupied = cells.Any(c =>
                    string.Equals(c.day, viewDay, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(c.timeslot, slot, StringComparison.OrdinalIgnoreCase));
                if (slotOccupied)
                    continue;

                cells.Add(new StaffScheduleGridCell
                {
                    scheduleid = scheduleId,
                    day = viewDay,
                    timeslot = slot,
                    subject = item.subject,
                    classname = item.classname,
                    room = item.room,
                    color = item.color,
                    istoday = true,
                    itemtype = item.itemtype,
                    replacementteachername = item.replacementteachername,
                    originalteachername = item.originalteachername,
                    note = item.note,
                });
            }
        }

        private static void ApplyStaffScheduleOverlayToCell(StaffScheduleGridCell cell, StaffScheduleTodayItem item)
        {
            cell.itemtype = item.itemtype;
            cell.subject = item.subject;
            cell.replacementteachername = item.replacementteachername;
            cell.originalteachername = item.originalteachername;
            cell.note = item.note;
            cell.istoday = true;
            if (string.Equals(item.itemtype, "substitute", StringComparison.OrdinalIgnoreCase))
                cell.color = item.color;
            else if (string.Equals(item.itemtype, "covered", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(item.itemtype, "on_leave", StringComparison.OrdinalIgnoreCase))
                cell.color = item.color;
        }

        private static DateTime ParsePageDate(string? dateValue, DateTime fallback)
        {
            if (!string.IsNullOrWhiteSpace(dateValue) &&
                DateTime.TryParse(dateValue, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return parsed.Date;
            }

            return fallback.Date;
        }

        private static bool DatesEqual(DateTime left, DateTime right)
        {
            return left.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ==
                   right.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static StaffScheduleTodayItem BuildStaffScheduleTodayItem(
            StaffSchedule schedule,
            List<string> timeSlots,
            DateTime selectedDate,
            DateTime now,
            string itemType,
            string replacementTeacher,
            string originalTeacher,
            string leaveType,
            string note,
            IReadOnlyDictionary<string, string> roomNames,
            string? subjectOverride = null)
        {
            var slot = ResolveScheduleGridTimeSlot(timeSlots, schedule.starttime, schedule.endtime);
            var subject = !string.IsNullOrWhiteSpace(subjectOverride)
                ? subjectOverride!
                : string.IsNullOrWhiteSpace(schedule.subject) ? "Lesson" : schedule.subject;
            return new StaffScheduleTodayItem
            {
                scheduleid = schedule.id ?? "",
                subject = subject,
                classname = schedule.classname ?? "N/A",
                room = FormatScheduleRoomDisplay(schedule.room, roomNames),
                timeslot = slot,
                time = FormatDisplayTimeRange(schedule.starttime, schedule.endtime),
                color = itemType switch
                {
                    "substitute" => "accent",
                    "covered" => "accent",
                    "on_leave" => "secondary",
                    _ => ResolveScheduleColor(schedule.classid),
                },
                itemtype = itemType,
                replacementteachername = replacementTeacher,
                originalteachername = originalTeacher,
                leavetype = leaveType,
                note = note,
                status = ResolveSlotStatusForDate(selectedDate, now, schedule.starttime, schedule.endtime),
                sortorder = (int)schedule.starttime.TotalMinutes,
            };
        }

        private static string ResolveSlotStatusForDate(DateTime selectedDate, DateTime now, TimeSpan start, TimeSpan end)
        {
            if (selectedDate.Date < now.Date)
                return "completed";
            if (selectedDate.Date > now.Date)
                return "scheduled";
            return ResolveClassSlotStatus(now, start, end);
        }

        public async Task<AdminStudentsPageRes> GetAdminStudentsPage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);

            var pageSize = req.pagesize <= 0 ? 50 : Math.Clamp(req.pagesize, 1, 100);
            var pageNo = req.page <= 0 ? 1 : req.page;
            var classFilter = string.Equals(req.classid, "all", StringComparison.OrdinalIgnoreCase) ? "" : req.classid ?? "";
            var enrollmentReq = new StudentEnrollmentSelectReq
            {
                organizationid = orgId,
                email = req.email,
                academicyear = req.listallyears ? "" : req.academicyear,
                listallyears = req.listallyears,
                classid = classFilter,
                search = req.search,
                iscurrent = true,
                page = pageNo,
                pagesize = pageSize,
            };

            var refsTask = referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
            });
            var totalTask = studentEnrollmentService.CountWithProfile(enrollmentReq);
            var enrollmentsTask = studentEnrollmentService.SelectWithProfile(enrollmentReq);
            var classesTask = classService.Select(new ClassSelectReq { organizationid = orgId });
            await Task.WhenAll(refsTask, totalTask, enrollmentsTask, classesTask);

            var refs = MapReferenceValues(await refsTask);
            var totalStudents = await totalTask;
            var enrollments = await enrollmentsTask;
            var classes = await classesTask;

            var rows = enrollments.Select(e =>
            {
                var gradeLabel = !string.IsNullOrWhiteSpace(e.classname)
                    ? e.classname
                    : string.Join("-", new[] { e.grade, e.section }.Where(x => !string.IsNullOrWhiteSpace(x)));
                var yearLabel = ResolveRefName(refs, "academic_year", e.academicyear);
                if (string.IsNullOrWhiteSpace(yearLabel))
                    yearLabel = e.academicyear ?? "";
                if (!string.IsNullOrWhiteSpace(yearLabel))
                    gradeLabel = $"{gradeLabel} ({yearLabel})";

                return new AdminStudentRowItem
                {
                    id = e.studentid ?? "",
                    studentid = !string.IsNullOrWhiteSpace(e.admissionnumber) ? e.admissionnumber : e.studentid ?? "",
                    name = ResolveDisplayName(e.firstname, e.lastname, e.fullname, e.email),
                    grade = gradeLabel.Trim(),
                    email = e.email ?? "",
                    phone = e.phone ?? "",
                    status = string.IsNullOrWhiteSpace(e.status) ? "current" : e.status,
                    enrollmentid = e.enrollmentid ?? "",
                    classid = e.classid ?? "",
                    classname = e.classname ?? "",
                    classgrade = e.grade ?? "",
                    section = e.section ?? "",
                    academicyear = e.academicyear ?? "",
                    rollnumber = e.rollnumber,
                    firstname = e.firstname ?? "",
                    lastname = e.lastname ?? "",
                    admissionnumber = e.admissionnumber ?? "",
                };
            }).ToList();

            var classOptions = classes.Select(c => new StaffClassOptionItem
            {
                id = c.id ?? "",
                name = c.name ?? "",
                grade = ResolveRefName(refs, "grade", c.grade) is var gradeName && !string.IsNullOrWhiteSpace(gradeName)
                    ? gradeName
                    : c.grade ?? "",
                section = ResolveRefName(refs, "class_section", c.section) is var sectionName && !string.IsNullOrWhiteSpace(sectionName)
                    ? sectionName
                    : c.section ?? "",
                academicyear = c.academicyear ?? "",
                admissionbatchid = c.admissionbatchid ?? "",
            }).ToList();

            return new AdminStudentsPageRes
            {
                rows = rows,
                classoptions = classOptions,
                referencevalues = refs,
                totalcount = totalStudents,
                page = pageNo,
                pagesize = pageSize,
            };
        }

        public async Task<AdminStaffPageRes> GetAdminStaffPage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);

            var refsTask = referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
            });
            var staffTask = staffService.Select(new StaffSelectReq { organizationid = orgId });
            await Task.WhenAll(refsTask, staffTask);

            var refs = MapReferenceValues(await refsTask);
            var staffList = await staffTask;

            var staffRows = staffList.Select(s => new AdminStaffRowItem
            {
                id = s.id ?? "",
                staffid = s.staffid ?? s.id ?? "",
                firstname = s.firstname ?? "",
                lastname = s.lastname ?? "",
                fullname = ResolveDisplayName(s.firstname, s.lastname, s.fullname, s.email),
                email = s.email ?? "",
                phone = s.phone ?? "",
                role = s.role ?? "",
                rolename = ResolveRefName(refs, "staff_role", s.role),
                department = s.department ?? "",
                departmentname = ResolveRefName(refs, "department", s.department),
                status = s.status ?? "",
                subjects = s.subjects_json ?? "",
                appinvitestatus = string.IsNullOrWhiteSpace(s.appinvitestatus) ? "not_invited" : s.appinvitestatus,
            }).ToList();

            return new AdminStaffPageRes
            {
                staff = staffRows,
                referencevalues = refs,
            };
        }

        public async Task<AdminTermsPageRes> GetAdminTermsPage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);

            var refsTask = referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
            });
            var termsTask = termService.Select(new TermSelectReq { organizationid = orgId });
            await Task.WhenAll(refsTask, termsTask);

            var refs = MapReferenceValues(await refsTask);
            var terms = await termsTask;

            var rows = terms.Select(t => new AdminTermRowItem
            {
                id = t.id ?? "",
                name = t.name ?? "",
                startdate = t.startdate == DateTime.MinValue
                    ? ""
                    : t.startdate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                enddate = t.enddate == DateTime.MinValue
                    ? ""
                    : t.enddate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                status = t.status ?? "",
                academicyear = t.academicyear ?? "",
                academicyearname = ResolveRefName(refs, "academic_year", t.academicyear),
                description = t.description ?? "",
            }).ToList();

            return new AdminTermsPageRes
            {
                terms = rows,
                referencevalues = refs,
            };
        }

        public async Task<AdminExamsPageRes> GetAdminExamsPage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);

            var refsTask = referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
            });
            var termsTask = termService.Select(new TermSelectReq { organizationid = orgId });
            var classesTask = classService.Select(new ClassSelectReq { organizationid = orgId });
            var seriesTask = examSeriesService.Select(new ExamSeriesSelectReq { organizationid = orgId });
            var sessionsTask = examSessionService.Select(new ExamSessionSelectReq { organizationid = orgId });
            await Task.WhenAll(refsTask, termsTask, classesTask, seriesTask, sessionsTask);

            var refs = MapReferenceValues(await refsTask);
            var terms = await termsTask;
            var termOptions = terms.Select(t => new AdminTermOptionItem
            {
                id = t.id ?? "",
                name = t.name ?? "",
                academicyear = t.academicyear ?? "",
                academicyearname = ResolveRefName(refs, "academic_year", t.academicyear),
                startdate = t.startdate,
                enddate = t.enddate,
            }).ToList();

            var classes = await classesTask;
            var classOptions = classes.Select(c => new AdminClassOptionItem
            {
                id = c.id ?? "",
                name = c.name ?? "",
                grade = ResolveRefName(refs, "grade", c.grade) is var g && !string.IsNullOrWhiteSpace(g) ? g : c.grade ?? "",
                graderefid = c.grade ?? "",
                section = ResolveRefName(refs, "class_section", c.section) is var s && !string.IsNullOrWhiteSpace(s) ? s : c.section ?? "",
                termid = c.termid ?? "",
                admissionbatchid = c.admissionbatchid ?? "",
            }).ToList();

            var seriesList = await seriesTask;
            var sessions = await sessionsTask;
            var sessionCountBySeries = sessions
                .GroupBy(s => s.examseriesid ?? "", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            var termById = terms.ToDictionary(t => t.id ?? "", t => t, StringComparer.OrdinalIgnoreCase);
            var seriesRows = seriesList.Select(s =>
            {
                termById.TryGetValue(s.termid ?? "", out var term);
                sessionCountBySeries.TryGetValue(s.id ?? "", out var count);
                return new AdminExamSeriesRowItem
                {
                    id = s.id ?? "",
                    name = s.name ?? "",
                    termid = s.termid ?? "",
                    termname = term?.name ?? "",
                    academicyear = s.academicyear ?? "",
                    startdate = s.startdate == DateTime.MinValue ? "" : s.startdate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    enddate = s.enddate == DateTime.MinValue ? "" : s.enddate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    status = s.status ?? "",
                    examtypename = ResolveRefName(refs, "assessment", s.examtyperefid),
                    sessioncount = count,
                };
            }).ToList();

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var halfDayEnd = await examOrganizationTimeService.GetExamHalfDayLatestEndAsync(db, orgId);
            var halfDayStr = halfDayEnd.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

            return new AdminExamsPageRes
            {
                series = seriesRows,
                termoptions = termOptions,
                classoptions = classOptions,
                referencevalues = refs,
                schedulingpolicy = new AdminExamSchedulingPolicyItem
                {
                    halfdaylatestend = halfDayStr,
                    halfdaypolicy = "",
                },
            };
        }

        public async Task<StudentExamTimetablePageRes> GetStudentExamTimetablePage(StudentExamTimetablePageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);
            var studentId = req.studentid?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(studentId))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Student ID is required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await parentAccessGuard.EnforceStudentSelfServiceReadAsync(db, req.email, orgId, studentId);

            return await GetStudentExamTimetableForAuthorizedOrgAsync(db, orgId, studentId);
        }

        internal async Task<StudentExamTimetablePageRes> GetStudentExamTimetableForAuthorizedOrgAsync(
            string orgId,
            string studentId)
        {
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            return await GetStudentExamTimetableForAuthorizedOrgAsync(db, orgId, studentId);
        }

        private async Task<StudentExamTimetablePageRes> GetStudentExamTimetableForAuthorizedOrgAsync(
            IDb db,
            string orgId,
            string studentId)
        {
            var enrollmentRows = await studentEnrollmentService.SelectWithProfile(new StudentEnrollmentSelectReq
            {
                organizationid = orgId,
                studentid = studentId,
                iscurrent = true,
            });
            var enrollment = enrollmentRows.FirstOrDefault();
            if (enrollment == null || string.IsNullOrWhiteSpace(enrollment.classid))
            {
                return new StudentExamTimetablePageRes { studentid = studentId };
            }

            if (!string.Equals(enrollment.studentid, studentId, StringComparison.OrdinalIgnoreCase))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Student enrollment does not match.");

            var sessions = await examSessionService.SelectPublishedForClassTransaction(db, orgId, enrollment.classid);
            var refs = MapReferenceValues(await referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
            }));

            var seriesList = await examSeriesService.Select(new ExamSeriesSelectReq { organizationid = orgId });
            var seriesById = seriesList.ToDictionary(s => s.id ?? "", s => s, StringComparer.OrdinalIgnoreCase);
            var subjectRefNames = refs
                .Where(r => string.Equals(NormalizeCategory(r.category), NormalizeCategory("subject"), StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrWhiteSpace(r.id))
                .GroupBy(r => r.id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().name, StringComparer.OrdinalIgnoreCase);
            var subjectNames = await ExamSubjectNames.ResolveAsync(db, orgId, subjectRefNames, sessions.Select(x => x.subjectid));

            var exams = sessions.Select(s =>
            {
                seriesById.TryGetValue(s.examseriesid ?? "", out var series);
                return new StudentExamTimetableItem
                {
                    sessionid = s.id ?? "",
                    seriesid = s.examseriesid ?? "",
                    seriesname = series?.name ?? "",
                    subjectid = s.subjectid ?? "",
                    subjectname = subjectNames.TryGetValue(s.subjectid ?? "", out var subjectName) ? subjectName : ResolveRefName(refs, "subject", s.subjectid ?? ""),
                    examdate = s.examdate == DateTime.MinValue ? "" : s.examdate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    starttime = FormatTimeOfDay(s.starttime),
                    endtime = FormatTimeOfDay(s.endtime),
                    durationminutes = s.durationminutes,
                    instructions = s.instructions ?? "",
                };
            }).ToList();

            return new StudentExamTimetablePageRes
            {
                studentid = studentId,
                studentname = ResolveDisplayName(enrollment.firstname, enrollment.lastname, enrollment.fullname, enrollment.email),
                classid = enrollment.classid ?? "",
                classname = enrollment.classname ?? "",
                grade = enrollment.grade ?? "",
                section = enrollment.section ?? "",
                exams = exams,
            };
        }

        private static string FormatTimeOfDay(TimeSpan time) =>
            DateTime.Today.Add(time).ToString("h:mm tt", CultureInfo.InvariantCulture);

        public async Task<AdminClassesPageRes> GetAdminClassesPage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);

            var refsTask = referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
            });
            var classesTask = classService.Select(new ClassSelectReq { organizationid = orgId });
            var staffTask = staffService.Select(new StaffSelectReq { organizationid = orgId });
            var termsTask = termService.Select(new TermSelectReq { organizationid = orgId });
            await Task.WhenAll(refsTask, classesTask, staffTask, termsTask);

            var refs = MapReferenceValues(await refsTask);
            var classes = await classesTask;
            var staffList = await staffTask;
            var terms = await termsTask;

            var classIds = classes
                .Select(c => c.id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var enrollmentsTask = GetCurrentEnrollmentsForClasses(orgId, classIds);
            var historicalTask = GetAllEnrollmentsForClasses(orgId, classIds);
            await Task.WhenAll(enrollmentsTask, historicalTask);

            var studentsByClass = (await enrollmentsTask)
                .GroupBy(e => e.classid ?? "", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(e => string.IsNullOrWhiteSpace(e.studentid) ? e.enrollmentid : e.studentid)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Count(),
                    StringComparer.OrdinalIgnoreCase);
            var historicalByClass = (await historicalTask)
                .GroupBy(e => e.classid ?? "", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(e => string.IsNullOrWhiteSpace(e.studentid) ? e.enrollmentid : e.studentid)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Count(),
                    StringComparer.OrdinalIgnoreCase);

            var staffById = staffList.ToDictionary(
                s => s.staffid ?? s.id ?? "",
                s => ResolveDisplayName(s.firstname, s.lastname, s.fullname, s.email),
                StringComparer.OrdinalIgnoreCase);

            var classRows = classes.Select(c =>
            {
                staffById.TryGetValue(c.classteacherid ?? "", out var teacherName);
                staffById.TryGetValue(c.classteacherid ?? "", out var mentorName);
                staffById.TryGetValue(c.assistantmentorid ?? "", out var assistantName);
                var current = studentsByClass.TryGetValue(c.id ?? "", out var count)
                    ? count
                    : 0;
                var historical = historicalByClass.TryGetValue(c.id ?? "", out var hist)
                    ? hist
                    : 0;

                return new AdminClassRowItem
                {
                    id = c.id ?? "",
                    name = c.name ?? "",
                    subject = "All Subjects",
                    teacher = !string.IsNullOrWhiteSpace(c.classteachername) ? c.classteachername : teacherName ?? "Not Assigned",
                    students = current,
                    historicalstudents = historical,
                    room = c.room ?? "",
                    schedule = "Mon-Fri, 8:00 AM - 3:00 PM",
                    mentorid = c.classteacherid ?? "",
                    mentorname = !string.IsNullOrWhiteSpace(c.classteachername) ? c.classteachername : mentorName ?? "",
                    assistantmentorid = c.assistantmentorid ?? "",
                    assistantmentorname = !string.IsNullOrWhiteSpace(c.assistantmentorname) ? c.assistantmentorname : assistantName ?? "",
                    grade = c.grade ?? "",
                    section = c.section ?? "",
                    capacity = c.capacity,
                    academicyear = c.academicyear ?? "",
                    termid = c.termid ?? "",
                    status = c.status ?? "",
                };
            }).ToList();

            return new AdminClassesPageRes
            {
                classes = classRows,
                referencevalues = refs,
                staffoptions = staffList.Select(s => new AdminStaffOptionItem
                {
                    id = s.staffid ?? s.id ?? "",
                    name = ResolveDisplayName(s.firstname, s.lastname, s.fullname, s.email),
                }).ToList(),
                termoptions = terms.Select(t => new AdminTermOptionItem
                {
                    id = t.id ?? "",
                    name = t.name ?? "",
                    academicyear = t.academicyear ?? "",
                    academicyearname = ResolveRefName(refs, "academic_year", t.academicyear),
                }).ToList(),
            };
        }

        public async Task<AdminSettingsPageRes> GetAdminSettingsPage(PageReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email);
            await SettingsAccess.RequireOwnerAdminAsync(dbprovider, orgId, req.email);

            var refs = MapReferenceValues(await referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
            }));

            var categoryCounts = refs
                .GroupBy(r => NormalizeCategory(r.category))
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            var admissionNumber = await admissionNumberService.GetSettings(orgId, req.email);

            var organization = await GetOrganizationBranding(orgId);
            string halfDay = "12:00";
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                var end = await examOrganizationTimeService.GetExamHalfDayLatestEndAsync(db, orgId);
                halfDay = end.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
            }

            return new AdminSettingsPageRes
            {
                referencevalues = refs,
                categorycounts = categoryCounts,
                admissionnumber = admissionNumber,
                organization = organization,
                halfdaylatestend = halfDay,
            };
        }

        public async Task<string> SaveExamHalfDayLatestEnd(PageReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email);
            await SettingsAccess.RequireOwnerAdminAsync(dbprovider, orgId, req.email);
            var raw = (req.halfdaylatestend ?? "").Trim();
            if (raw.Length == 5) raw += ":00";
            if (!TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out var parsed)
                || parsed < TimeSpan.Zero
                || parsed >= TimeSpan.FromDays(1))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter a time like 12:00.");
            var stored = parsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var current = await examOrganizationTimeService.GetOrganizationSettingsJsonAsync(db, orgId);
            var next = ExamOrganizationTimeService.MergeHalfDayLatestEnd(current, stored);
            var cmd = db.GetCommand(@"
                UPDATE organizations
                SET settings = @settings, updated_at = @updated_at
                WHERE id = @id AND is_active = true");
            db.AddParameter(cmd, "settings", DbTypes.Types.Json).Value = next;
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = orgId;
            await db.ExecuteNonQuery(cmd);
            return parsed.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        }

        public async Task<OrganizationBrandingItem> GetOrganizationBranding(string organizationId)
        {
            if (string.IsNullOrWhiteSpace(organizationId))
                return new OrganizationBrandingItem();

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            const string query = @"
                SELECT
                    id, name, slug, email, phone,
                    address_street, address_city, address_state, address_zip_code, address_country,
                    logo_url, logo_asset_id, website, brand_primary_color
                FROM organizations
                WHERE id = @id AND is_active = true
                LIMIT 1
            ";

            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = organizationId.Trim();

            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                return new OrganizationBrandingItem { id = organizationId };

            return MapOrganizationBranding(reader);
        }

        public async Task<OrganizationBrandingItem> GetOrganizationBrandingPage(PageReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email);
            return await GetOrganizationBranding(orgId);
        }

        public async Task<OrganizationBrandingItem> SaveOrganizationBranding(SaveOrganizationBrandingReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email);
            await SettingsAccess.RequireOwnerAdminAsync(dbprovider, orgId, req.email);
            if (string.IsNullOrWhiteSpace(req.name))
                throw new AppException(AppException.ErrorCodes.BadRequest, "School name is required.");

            var logoAssetId = (req.logoassetid ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(logoAssetId))
                await EnsureOrganizationAssetBelongsToOrg(orgId, logoAssetId);

            var brandColor = NormalizeBrandPrimaryColor(req.brandprimarycolor);

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            const string query = @"
                UPDATE organizations
                SET
                    name = @name,
                    email = @email,
                    phone = @phone,
                    address_street = @address_street,
                    address_city = @address_city,
                    address_state = @address_state,
                    address_zip_code = @address_zip_code,
                    address_country = @address_country,
                    website = @website,
                    logo_asset_id = @logo_asset_id,
                    brand_primary_color = @brand_primary_color,
                    updated_at = @updated_at,
                    updated_by = @updated_by
                WHERE id = @id AND is_active = true
            ";

            var cmd = db.GetCommand(query);
            var now = DateTime.UtcNow;
            var actor = string.IsNullOrWhiteSpace(req.email) ? "admin" : req.email.Trim();

            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "name", DbTypes.Types.String).Value = req.name.Trim();
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = req.organizationemail?.Trim() ?? "";
            db.AddParameter(cmd, "phone", DbTypes.Types.String).Value = req.phone?.Trim() ?? "";
            db.AddParameter(cmd, "address_street", DbTypes.Types.String).Value = req.addressstreet?.Trim() ?? "";
            db.AddParameter(cmd, "address_city", DbTypes.Types.String).Value = req.addresscity?.Trim() ?? "";
            db.AddParameter(cmd, "address_state", DbTypes.Types.String).Value = req.addressstate?.Trim() ?? "";
            db.AddParameter(cmd, "address_zip_code", DbTypes.Types.String).Value = req.addresszipcode?.Trim() ?? "";
            db.AddParameter(cmd, "address_country", DbTypes.Types.String).Value = req.addresscountry?.Trim() ?? "";
            db.AddParameter(cmd, "website", DbTypes.Types.String).Value = req.website?.Trim() ?? "";
            db.AddParameter(cmd, "logo_asset_id", DbTypes.Types.String).Value =
                string.IsNullOrWhiteSpace(logoAssetId) ? DBNull.Value : logoAssetId;
            db.AddParameter(cmd, "brand_primary_color", DbTypes.Types.String).Value =
                string.IsNullOrWhiteSpace(brandColor) ? DBNull.Value : brandColor;
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = now;
            db.AddParameter(cmd, "updated_by", DbTypes.Types.String).Value = actor;

            var rows = await db.ExecuteNonQuery(cmd);
            if (rows <= 0)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Organization not found or could not be updated.");

            return await GetOrganizationBranding(orgId);
        }

        private async Task EnsureOrganizationAssetBelongsToOrg(string orgId, string assetId)
        {
            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            const string query = @"
                SELECT 1 FROM organization_assets
                WHERE id = @id AND organization_id = @organization_id AND is_active = true
                LIMIT 1
            ";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = assetId;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;

            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                throw new AppException(AppException.ErrorCodes.BadRequest, "Invalid logo asset for this organization.");
        }

        private static OrganizationBrandingItem MapOrganizationBranding(DbDataReader reader)
        {
            string ReadStr(string col) =>
                reader[col] == DBNull.Value ? "" : reader[col]?.ToString()?.Trim() ?? "";

            return new OrganizationBrandingItem
            {
                id = ReadStr("id"),
                name = ReadStr("name"),
                slug = ReadStr("slug"),
                email = ReadStr("email"),
                phone = ReadStr("phone"),
                addressstreet = ReadStr("address_street"),
                addresscity = ReadStr("address_city"),
                addressstate = ReadStr("address_state"),
                addresszipcode = ReadStr("address_zip_code"),
                addresscountry = ReadStr("address_country"),
                website = ReadStr("website"),
                logourl = ReadStr("logo_url"),
                logoassetid = ReadStr("logo_asset_id"),
                brandprimarycolor = ReadStr("brand_primary_color"),
            };
        }

        private static string NormalizeBrandPrimaryColor(string? value)
        {
            var v = (value ?? "").Trim();
            if (string.IsNullOrEmpty(v))
                return "";

            if (!v.StartsWith("#", StringComparison.Ordinal))
                v = "#" + v;

            if (v.Length == 4)
            {
                v = "#" + v[1] + v[1] + v[2] + v[2] + v[3] + v[3];
            }

            if (v.Length != 7)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Brand color must be a hex value like #RRGGBB.");

            for (var i = 1; i < 7; i++)
            {
                var c = v[i];
                var isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Brand color must be a hex value like #RRGGBB.");
            }

            return v.ToUpperInvariant();
        }

        public async Task<AdmissionNumberSettings> GetAdmissionNumberSettings(PageReq req)
        {
            return await admissionNumberService.GetSettings(req.organizationid, req.email);
        }

        public async Task<AdmissionNumberSettings> SaveAdmissionNumberSettings(AdmissionNumberSettingsSaveReq req)
        {
            return await admissionNumberService.SaveSettings(req);
        }

        public async Task<AdminOnboardingPageRes> GetAdminOnboardingPage(PageReq req)
        {
            var orgId = ResolveOrganizationId(req.organizationid);

            var refs = MapReferenceValues(await referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
            }));

            var terms = await termService.Select(new TermSelectReq { organizationid = orgId });
            var isCollege = await IsCollegeOrganizationAsync(orgId);
            var requiredCategories = isCollege
                ? RequiredOnboardingCategories.Where(c => !string.Equals(c, "grade", StringComparison.OrdinalIgnoreCase)).ToArray()
                : RequiredOnboardingCategories;

            var categoryCounts = refs
                .GroupBy(r => NormalizeCategory(r.category))
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            var completedSteps = requiredCategories.Count(cat => (categoryCounts.TryGetValue(cat, out var count) ? count : 0) > 0);
            if (terms.Count > 0)
                completedSteps++;

            var totalSteps = requiredCategories.Length + 1;
            if (isCollege)
            {
                totalSteps++;
                var classes = await classService.Select(new ClassSelectReq { organizationid = orgId });
                if (classes.Any(c => !string.IsNullOrWhiteSpace(c.admissionbatchid)))
                    completedSteps++;
            }
            var isComplete = completedSteps == totalSteps;

            var termRows = terms.Select(t => new AdminTermRowItem
            {
                id = t.id ?? "",
                name = t.name ?? "",
                startdate = t.startdate == DateTime.MinValue
                    ? ""
                    : t.startdate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                enddate = t.enddate == DateTime.MinValue
                    ? ""
                    : t.enddate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                status = t.status ?? "",
                academicyear = t.academicyear ?? "",
                academicyearname = ResolveRefName(refs, "academic_year", t.academicyear),
                description = t.description ?? "",
            }).ToList();

            return new AdminOnboardingPageRes
            {
                referencevalues = refs,
                terms = termRows,
                iscomplete = isComplete,
                progresspercent = (int)Math.Round(100.0 * completedSteps / totalSteps, MidpointRounding.AwayFromZero),
            };
        }

        private async Task<bool> IsCollegeOrganizationAsync(string orgId)
        {
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var command = db.GetCommand(@"
                SELECT COALESCE(type, '') FROM organizations WHERE id::text = @organization_id LIMIT 1");
            db.AddParameter(command, "organization_id", DbTypes.Types.String).Value = orgId;
            using DbDataReader reader = await db.Execute(command);
            if (!await reader.ReadAsync()) return false;
            var type = (reader[0]?.ToString() ?? "").Trim().ToLowerInvariant();
            return type is "college" or "university";
        }

        private string ResolveOrganizationId(string orgId)
        {
            var org = orgId?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(org))
                return org;
            if (requeststate.usercontext?.organisationid > 0)
                return requeststate.usercontext.organisationid.ToString(CultureInfo.InvariantCulture);
            throw new AppException(AppException.ErrorCodes.BadRequest, "Organization ID is required.");
        }

        private static List<ReferenceValueItem> MapReferenceValues(List<ReferenceValue> values)
        {
            return values.Select(v => new ReferenceValueItem
            {
                id = v.id ?? "",
                category = v.category ?? "",
                code = v.code ?? "",
                name = v.name ?? "",
                displayorder = v.displayorder,
                status = v.status ?? "",
            }).ToList();
        }

        private static string ResolveRefName(List<ReferenceValueItem> refs, string category, string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return "";

            var normalizedCategory = NormalizeCategory(category);
            var match = refs.FirstOrDefault(r =>
                string.Equals(NormalizeCategory(r.category), normalizedCategory, StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(r.id, id, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(r.code, id, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(r.name, id, StringComparison.OrdinalIgnoreCase)));

            return match?.name ?? id;
        }

        private static string FormatTimeRange(string start, string end)
        {
            var formattedStart = FormatClockTime(start);
            var formattedEnd = FormatClockTime(end);
            if (string.IsNullOrWhiteSpace(formattedStart) && string.IsNullOrWhiteSpace(formattedEnd))
                return "";
            if (string.IsNullOrWhiteSpace(formattedEnd))
                return formattedStart;
            return $"{formattedStart} - {formattedEnd}";
        }

        private static string FormatClockTime(string time)
        {
            if (string.IsNullOrWhiteSpace(time))
                return "";

            if (DateTime.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return parsed.ToString("h:mm tt", CultureInfo.InvariantCulture);

            var parts = time.Split(':');
            if (parts.Length < 2 || !int.TryParse(parts[0], out var hours))
                return time;

            var minutes = parts[1].Length >= 2 ? parts[1][..2] : parts[1];
            var ampm = hours >= 12 ? "PM" : "AM";
            var displayHours = hours % 12;
            if (displayHours == 0)
                displayHours = 12;

            return $"{displayHours}:{minutes} {ampm}";
        }

        private static string ResolveDisplayName(string first, string last, string full, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(full))
                return full.Trim();

            var combined = string.Join(" ", new[] { first, last }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim();
            if (!string.IsNullOrWhiteSpace(combined))
                return combined;

            return fallback?.Trim() ?? "";
        }

        private async Task<List<StudentEnrollmentWithProfile>> GetCurrentEnrollmentsForClasses(string orgId, HashSet<string> classIds)
        {
            if (classIds.Count == 0)
                return new List<StudentEnrollmentWithProfile>();

            var all = await studentEnrollmentService.SelectWithProfile(new StudentEnrollmentSelectReq
            {
                organizationid = orgId,
                iscurrent = true,
            });

            return all.Where(e => classIds.Contains(e.classid ?? "")).ToList();
        }

        private async Task<List<StudentEnrollmentWithProfile>> GetAllEnrollmentsForClasses(string orgId, HashSet<string> classIds)
        {
            if (classIds.Count == 0)
                return new List<StudentEnrollmentWithProfile>();

            var all = await studentEnrollmentService.SelectWithProfile(new StudentEnrollmentSelectReq
            {
                organizationid = orgId,
                listallyears = true,
            });

            return all.Where(e => classIds.Contains(e.classid ?? "")).ToList();
        }

        private static (List<StaffSchedule> schedules, Dictionary<string, Class> classById) FilterSchedulesForStaff(
            List<Class> assignedClasses,
            List<StaffSchedule> allSchedules)
        {
            var classById = new Dictionary<string, Class>(StringComparer.OrdinalIgnoreCase);

            if (assignedClasses.Count > 0)
            {
                var allowedClassIds = assignedClasses
                    .Select(c => c.id)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (var cls in assignedClasses)
                {
                    if (!string.IsNullOrWhiteSpace(cls.id))
                        classById[cls.id] = cls;
                }

                var schedules = allSchedules
                    .Where(s => allowedClassIds.Contains(s.classid ?? ""))
                    .ToList();
                return (schedules, classById);
            }

            var scheduleClassIds = allSchedules
                .Select(s => s.classid)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var schedule in allSchedules)
            {
                if (string.IsNullOrWhiteSpace(schedule.classid) || classById.ContainsKey(schedule.classid))
                    continue;

                classById[schedule.classid] = new Class
                {
                    id = schedule.classid,
                    name = schedule.classname ?? "",
                };
            }

            return (allSchedules.Where(s => scheduleClassIds.Contains(s.classid ?? "")).ToList(), classById);
        }

        private static string ResolveClassSlotStatus(DateTime now, TimeSpan start, TimeSpan end)
        {
            var startDt = now.Date.Add(start);
            var endDt = now.Date.Add(end);
            if (now > endDt)
                return "completed";
            if (now >= startDt && now <= endDt)
                return "ongoing";
            return "upcoming";
        }

        public static string BuildNextClassIn(DateTime now, List<StaffSchedule> allSchedules)
        {
            if (allSchedules == null || allSchedules.Count == 0)
                return "—";

            var todayKey = NormalizeWeekday(now.ToString("dddd", CultureInfo.InvariantCulture));
            var upcomingToday = allSchedules
                .Where(s => string.Equals(NormalizeWeekday(s.day), todayKey, StringComparison.OrdinalIgnoreCase))
                .Where(s => now.Date.Add(s.starttime) > now)
                .OrderBy(s => s.starttime)
                .ToList();

            if (upcomingToday.Count > 0)
            {
                var diff = now.Date.Add(upcomingToday[0].starttime) - now;
                var totalMinutes = (int)Math.Round(diff.TotalMinutes, MidpointRounding.AwayFromZero);
                if (totalMinutes > 0)
                {
                    var hours = totalMinutes / 60;
                    var minutes = totalMinutes % 60;
                    return hours > 0 ? $"{hours}h {minutes}m" : $"{minutes} min";
                }
            }

            for (var offset = 1; offset <= 7; offset++)
            {
                var targetDate = now.Date.AddDays(offset);
                var dayKey = NormalizeWeekday(targetDate.ToString("dddd", CultureInfo.InvariantCulture));
                var nextSlot = allSchedules
                    .Where(s => string.Equals(NormalizeWeekday(s.day), dayKey, StringComparison.OrdinalIgnoreCase))
                    .Where(s => offset < 7 || s.starttime > now.TimeOfDay)
                    .OrderBy(s => s.starttime)
                    .FirstOrDefault();

                if (nextSlot != null)
                {
                    var dayLabel = targetDate.ToString("ddd", CultureInfo.InvariantCulture);
                    var timeLabel = FormatClockTime(FormatTimeSpan(nextSlot.starttime));
                    return $"{dayLabel} {timeLabel}".Trim();
                }
            }

            return "—";
        }

        private static string FormatTimeSpan(TimeSpan time)
        {
            return time.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        }

        private static string NormalizeWeekday(string day)
        {
            if (string.IsNullOrWhiteSpace(day))
                return "";

            var trimmed = day.Trim().ToLower(CultureInfo.InvariantCulture);
            return trimmed switch
            {
                "monday" or "mon" => "Monday",
                "tuesday" or "tue" or "tues" => "Tuesday",
                "wednesday" or "wed" => "Wednesday",
                "thursday" or "thu" or "thur" or "thurs" => "Thursday",
                "friday" or "fri" => "Friday",
                "saturday" or "sat" => "Saturday",
                "sunday" or "sun" => "Sunday",
                _ => char.ToUpper(trimmed[0], CultureInfo.InvariantCulture) + trimmed[1..],
            };
        }

        private static string NormalizeCategory(string category)
        {
            return (category ?? "").Trim().ToLower(CultureInfo.InvariantCulture);
        }

        private static string ResolveScheduleColor(string classId)
        {
            if (string.IsNullOrWhiteSpace(classId))
                return ScheduleColors[0];

            var index = Math.Abs(classId[0]) % ScheduleColors.Length;
            return ScheduleColors[index];
        }

        private async Task<List<string>> BuildStaffScheduleTimeSlots(
            string orgId,
            List<StaffSchedule> schedules,
            Dictionary<string, Class> classById)
        {
            var gradeIds = schedules
                .Select(s => s.classid ?? "")
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => classById.TryGetValue(id, out var cls) ? cls.grade ?? "" : "")
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var slotMinutes = new SortedDictionary<int, string>();
            var periodsByGrade = await BoundedParallel.MapAsync(gradeIds, gradeId => gradePeriodService.Select(new GradePeriodSelectReq
            {
                organizationid = orgId,
                gradeid = gradeId,
            }));
            foreach (var periods in periodsByGrade)
            {
                foreach (var period in periods.Where(p => p.isactive).OrderBy(p => p.displayorder).ThenBy(p => p.starttime))
                {
                    var label = FormatClockTime(FormatTimeSpan(period.starttime));
                    if (string.IsNullOrWhiteSpace(label))
                        continue;
                    var minutes = (int)period.starttime.TotalMinutes;
                    if (!slotMinutes.ContainsKey(minutes))
                        slotMinutes[minutes] = label;
                }
            }

            if (slotMinutes.Count > 0)
                return slotMinutes.Values.ToList();

            var periodRefs = MapReferenceValues(await referenceValueService.Select(new ReferenceValueSelectReq
            {
                organizationid = orgId,
                category = "period",
            }))
            .OrderBy(r => r.displayorder)
            .ToList();

            if (periodRefs.Count > 0)
                return periodRefs.Select(r => r.name).ToList();

            return DefaultTimeSlots.ToList();
        }

        private static string ResolveScheduleGridTimeSlot(List<string> timeSlots, TimeSpan start, TimeSpan end)
        {
            var startLabel = FormatClockTime(FormatTimeSpan(start));
            if (!string.IsNullOrWhiteSpace(startLabel))
            {
                var exact = timeSlots.FirstOrDefault(s =>
                    string.Equals(s, startLabel, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(exact))
                    return exact;
            }

            var matched = FindMatchingTimeSlot(timeSlots, start, end);
            if (!string.IsNullOrWhiteSpace(matched))
                return matched;

            if (!string.IsNullOrWhiteSpace(startLabel))
            {
                if (!timeSlots.Contains(startLabel, StringComparer.OrdinalIgnoreCase))
                {
                    timeSlots.Add(startLabel);
                    timeSlots.Sort((a, b) =>
                        ParseMinutesFromTimeString(a).CompareTo(ParseMinutesFromTimeString(b)));
                }
                return startLabel;
            }

            return "";
        }

        private async Task<Dictionary<string, string>> LoadSchoolRoomNameMapAsync(string orgId)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(orgId))
                return map;

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            const string sql = @"
                SELECT id, name FROM school_rooms
                WHERE organization_id = @organization_id";
            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                var id = reader["id"]?.ToString()?.Trim() ?? "";
                var name = reader["name"]?.ToString()?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
                    continue;
                map[id] = name;
            }

            return map;
        }

        private static string FormatScheduleRoomDisplay(string? roomRef, IReadOnlyDictionary<string, string> roomNames)
        {
            if (string.IsNullOrWhiteSpace(roomRef))
                return "N/A";
            var raw = roomRef.Trim();
            if (roomNames.TryGetValue(raw, out var name) && !string.IsNullOrWhiteSpace(name))
                return name;
            return raw;
        }

        private static string FormatDisplayTimeRange(TimeSpan start, TimeSpan end)
        {
            return FormatTimeRange(FormatTimeSpan(start), FormatTimeSpan(end));
        }

        private static string? FindMatchingTimeSlot(IReadOnlyList<string> timeSlots, TimeSpan start, TimeSpan end)
        {
            var startMinutes = (int)start.TotalMinutes;
            var endMinutes = (int)end.TotalMinutes;

            foreach (var slot in timeSlots)
            {
                var slotMinutes = ParseMinutesFromTimeString(slot);
                if (slotMinutes == startMinutes)
                    return slot;
                if (slotMinutes >= startMinutes && slotMinutes < endMinutes)
                    return slot;
            }

            return null;
        }

        private static int ParseMinutesFromTimeString(string time)
        {
            if (string.IsNullOrWhiteSpace(time))
                return 0;

            if (DateTime.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return parsed.Hour * 60 + parsed.Minute;

            var parts = time.Split(':');
            if (parts.Length < 2)
                return 0;

            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var hours))
                return 0;

            var minutePart = parts[1].Trim();
            var minuteDigits = new string(minutePart.TakeWhile(char.IsDigit).ToArray());
            if (!int.TryParse(minuteDigits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes))
                minutes = 0;

            var upper = time.ToUpper(CultureInfo.InvariantCulture);
            if (upper.Contains("PM", StringComparison.Ordinal) && hours < 12)
                hours += 12;
            if (upper.Contains("AM", StringComparison.Ordinal) && hours == 12)
                hours = 0;

            return hours * 60 + minutes;
        }
    }
}
