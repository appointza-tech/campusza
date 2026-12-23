using Campusza.Models;
using Campusza.Models.Campusza;
using Campusza.Utils;
using System.Data.Common;
using System.Globalization;

namespace Campusza.Services.Campusza
{
    public class ExamMarkService
    {
        private readonly IDbProvider dbprovider;
        private readonly OrganizationIdResolver organizationIdResolver;
        private readonly ExamSeriesService examSeriesService;
        private readonly ExamSessionService examSessionService;
        private readonly StudentEnrollmentService studentEnrollmentService;
        private readonly ExamAuditService examAuditService;
        private readonly ExamValidationService examValidationService;
        private readonly RequestState requeststate;
        private readonly ClassService classService;
        private readonly StaffService staffService;
        private readonly UserService userService;
        private readonly ReferenceValueService referenceValueService;
        private readonly ExamSeatingService examSeatingService;
        private readonly CampuszaCache? cache;

        public ExamMarkService(
            IDbProvider dbprovider,
            OrganizationIdResolver organizationIdResolver,
            ExamSeriesService examSeriesService,
            ExamSessionService examSessionService,
            StudentEnrollmentService studentEnrollmentService,
            ExamAuditService examAuditService,
            ExamValidationService examValidationService,
            RequestState requeststate,
            ClassService classService,
            StaffService staffService,
            UserService userService,
            ReferenceValueService referenceValueService,
            ExamSeatingService examSeatingService,
            CampuszaCache? cache = null)
        {
            this.dbprovider = dbprovider;
            this.organizationIdResolver = organizationIdResolver;
            this.examSeriesService = examSeriesService;
            this.examSessionService = examSessionService;
            this.studentEnrollmentService = studentEnrollmentService;
            this.examAuditService = examAuditService;
            this.examValidationService = examValidationService;
            this.requeststate = requeststate;
            this.classService = classService;
            this.staffService = staffService;
            this.userService = userService;
            this.referenceValueService = referenceValueService;
            this.examSeatingService = examSeatingService;
            this.cache = cache;
        }

        public async Task<ExamMarkGetRegisterRes> GetRegister(ExamMarkGetRegisterReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            if (string.IsNullOrWhiteSpace(req.examseriesid) || string.IsNullOrWhiteSpace(req.classid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series and class are required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
            await EnsureCanViewRegisterTransaction(db, orgId, req.classid, caller);

            return await BuildRegisterResponseTransaction(db, orgId, req.examseriesid, req.classid);
        }

        public async Task<ExamMarkSaveRegisterRes> SaveRegister(ExamMarkSaveRegisterReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            if (string.IsNullOrWhiteSpace(req.examseriesid) || string.IsNullOrWhiteSpace(req.classid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series and class are required.");

            if (req.cells == null || req.cells.Count == 0)
            {
                return new ExamMarkSaveRegisterRes { savedcount = 0, marksstatus = ExamMarksWorkflowStatuses.Draft };
            }

            ExamMarkRules.EnsureNoDuplicateCells(req.cells);

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await db.BeginTransaction();
            try
            {
                var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
                var series = await examSeriesService.GetByIdTransaction(db, orgId, req.examseriesid)
                    ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series not found.");
                ExamTenantGuard.EnsureSameOrganization(orgId, series.organizationid, "Exam series");

                var register = await LoadRegisterTransaction(db, orgId, req.examseriesid, req.classid);
                EnsureRegisterEditable(register, caller.isAdmin, allowSubmittedAdminEdit: caller.isAdmin);

                if (!caller.isAdmin && string.Equals(register?.marksstatus, ExamMarksWorkflowStatuses.Submitted, StringComparison.OrdinalIgnoreCase))
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Submitted registers cannot be edited by staff.");

                if (register == null)
                    await InsertRegisterDraftTransaction(db, orgId, req.examseriesid, req.classid, ResolveActor());

                var sessions = await examSessionService.SelectTransaction(db, new ExamSessionSelectReq
                {
                    organizationid = orgId,
                    examseriesid = req.examseriesid,
                    classid = req.classid,
                });
                var sessionById = sessions.ToDictionary(s => s.id, StringComparer.OrdinalIgnoreCase);

                var cls = (await classService.SelectTransaction(db, new ClassSelectReq { organizationid = orgId, id = req.classid }))
                    .FirstOrDefault()
                    ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Class not found.");
                ExamTenantGuard.EnsureSameOrganization(orgId, cls.organizationid, "Class");

                var enrollments = await studentEnrollmentService.SelectTransaction(db, new StudentEnrollmentSelectReq
                {
                    organizationid = orgId,
                    classid = req.classid,
                    iscurrent = true,
                });
                var enrollmentById = enrollments.Where(e => e.isactive).ToDictionary(e => e.id, StringComparer.OrdinalIgnoreCase);

                var staffCtx = await LoadStaffEditContextTransaction(db, orgId, caller, cls);
                var actor = ResolveActor();
                var now = DateTime.UtcNow;
                var saved = 0;

                foreach (var cell in req.cells)
                {
                    if (!sessionById.TryGetValue(cell.sessionid ?? "", out var session))
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Session is not linked to this class and series.");

                    if (!caller.isAdmin && !ExamMarkAccess.StaffCanEnterMarksForSession(
                            staffCtx.staff, cls, session.subjectid, staffCtx.isClassTeacherOrMentor, staffCtx.teachesSubject(session.subjectid, req.classid)))
                    {
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Not authorized to edit marks for this subject.");
                    }

                    if (!enrollmentById.TryGetValue(cell.enrollmentid ?? "", out _))
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Enrollment is not in this class.");

                    ExamMarkRules.ValidateAttendanceAndMarks(
                        cell.attendancestatus ?? ExamMarkAttendanceStatuses.Pending,
                        cell.marksobtained,
                        session.maxmarks,
                        out var validationError);
                    if (validationError != null)
                        throw new AppException(AppException.ErrorCodes.BadRequest, validationError);

                    if (cell.expectedupdatedat.HasValue)
                    {
                        var existingUpdated = await GetMarkUpdatedAtTransaction(db, orgId, session.id, cell.enrollmentid!);
                        if (existingUpdated.HasValue)
                        {
                            var expected = cell.expectedupdatedat.Value.ToUniversalTime();
                            var actual = existingUpdated.Value.ToUniversalTime();
                            if (actual != expected)
                            {
                                throw new AppException(AppException.ErrorCodes.BadRequest,
                                    "Mark was updated by another user. Refresh and retry.");
                            }
                        }
                    }

                    await UpsertMarkTransaction(db, orgId, session, cell.enrollmentid!, cell, actor, now);
                    saved++;
                }

                await examAuditService.AppendAsync(db, orgId, "exam_class_mark_register",
                    RegisterKey(req.examseriesid, req.classid), "SaveRegister",
                    after: new { saved });

                await db.CommitTransaction();
                cache?.Invalidate(orgId, CampuszaCache.Exams);

                register = await LoadRegisterTransaction(db, orgId, req.examseriesid, req.classid);
                return new ExamMarkSaveRegisterRes
                {
                    savedcount = saved,
                    marksstatus = register?.marksstatus ?? ExamMarksWorkflowStatuses.Draft,
                };
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task<ExamMarkGetRegisterRes> SubmitRegister(ExamMarkRegisterWorkflowReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await db.BeginTransaction();
            try
            {
                var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
                // Staff submit for approval; admins may also submit after entering marks themselves.

                var register = await LoadRegisterTransaction(db, orgId, req.examseriesid, req.classid)
                    ?? throw new AppException(AppException.ErrorCodes.BadRequest,
                        "Save the marks at least once before submitting this class for approval.");
                if (!string.Equals(register.marksstatus, ExamMarksWorkflowStatuses.Draft, StringComparison.OrdinalIgnoreCase))
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Only draft registers can be submitted.");

                var grid = await BuildRegisterResponseTransaction(db, orgId, req.examseriesid, req.classid);
                foreach (var student in grid.students)
                {
                    foreach (var cell in student.cells)
                    {
                        if (!ExamMarkRules.IsMarkCellCompleteForSubmit(cell.attendancestatus, cell.marksobtained))
                            throw new AppException(AppException.ErrorCodes.BadRequest,
                                "All students must have attendance and marks resolved before submission.");
                    }
                }

                await UpdateRegisterStatusTransaction(db, orgId, req.examseriesid, req.classid,
                    ExamMarksWorkflowStatuses.Submitted, ResolveActor(), submitted: true);

                await examAuditService.AppendAsync(db, orgId, "exam_class_mark_register",
                    RegisterKey(req.examseriesid, req.classid), "SubmitRegister");

                await db.CommitTransaction();
                cache?.Invalidate(orgId, CampuszaCache.Exams);
                return await BuildRegisterResponseTransaction(db, orgId, req.examseriesid, req.classid);
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task<ExamMarkGetRegisterRes> ApproveRegister(ExamMarkRegisterWorkflowReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await db.BeginTransaction();
            try
            {
                var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
                if (!caller.isAdmin)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Only administrators can approve mark registers.");

                var register = await LoadRegisterTransaction(db, orgId, req.examseriesid, req.classid)
                    ?? throw new AppException(AppException.ErrorCodes.BadRequest, "No mark register found for this class.");
                if (!string.Equals(register.marksstatus, ExamMarksWorkflowStatuses.Submitted, StringComparison.OrdinalIgnoreCase))
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Only submitted registers can be approved.");

                await UpdateRegisterStatusTransaction(db, orgId, req.examseriesid, req.classid,
                    ExamMarksWorkflowStatuses.Approved, ResolveActor(), approved: true);

                await examAuditService.AppendAsync(db, orgId, "exam_class_mark_register",
                    RegisterKey(req.examseriesid, req.classid), "ApproveRegister");

                await db.CommitTransaction();
                cache?.Invalidate(orgId, CampuszaCache.Exams);
                return await BuildRegisterResponseTransaction(db, orgId, req.examseriesid, req.classid);
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task<ExamMarkGetRegisterRes> ReopenRegister(ExamMarkRegisterWorkflowReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            if (string.IsNullOrWhiteSpace(req.reason))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Reopen reason is required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await db.BeginTransaction();
            try
            {
                var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
                if (!caller.isAdmin)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Only administrators can reopen mark registers.");

                var register = await LoadRegisterTransaction(db, orgId, req.examseriesid, req.classid)
                    ?? throw new AppException(AppException.ErrorCodes.BadRequest, "No mark register found for this class.");
                if (string.Equals(register.marksstatus, ExamMarksWorkflowStatuses.Draft, StringComparison.OrdinalIgnoreCase))
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Register is already draft.");

                var before = new { register.marksstatus };
                await UpdateRegisterStatusTransaction(db, orgId, req.examseriesid, req.classid,
                    ExamMarksWorkflowStatuses.Draft, ResolveActor(), resetWorkflow: true);

                await examAuditService.AppendAsync(db, orgId, "exam_class_mark_register",
                    RegisterKey(req.examseriesid, req.classid), "ReopenRegister", req.reason, before);

                await db.CommitTransaction();
                cache?.Invalidate(orgId, CampuszaCache.Exams);
                return await BuildRegisterResponseTransaction(db, orgId, req.examseriesid, req.classid);
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task<ExamMarkPublishResultsRes> PublishResults(ExamMarkPublishResultsReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await db.BeginTransaction();
            try
            {
                var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
                if (!caller.isAdmin)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Only administrators can publish exam results.");

                var series = await examSeriesService.GetByIdTransaction(db, orgId, req.examseriesid)
                    ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series not found.");

                // Owner publish: auto-approve complete class registers so results are not blocked
                // when staff skipped Submit or the owner entered marks themselves.
                await AutoApproveCompleteRegistersForPublishTransaction(db, orgId, req.examseriesid, ResolveActor());

                var validation = await ValidateResultsPublicationTransaction(db, orgId, req.examseriesid);
                if (!validation.isvalid)
                {
                    await db.RollbackTransaction();
                    return new ExamMarkPublishResultsRes { success = false, errors = validation.errors };
                }

                examValidationService.EnsureSeriesTransition(series.status, ExamSeriesStatuses.ResultsPublished);
                series.status = ExamSeriesStatuses.ResultsPublished;
                series.updatedat = DateTime.UtcNow;
                series.updatedby = ResolveActor();
                await UpdateSeriesStatusTransaction(db, series);

                const string insertPub = @"
                    INSERT INTO exam_result_publications (id, organization_id, exam_series_id, published_by, published_at, remarks, status)
                    VALUES (@id, @organization_id, @exam_series_id, @published_by, @published_at, @remarks, 'Published')";
                var pubCmd = db.GetCommand(insertPub);
                db.AddParameter(pubCmd, "id", DbTypes.Types.String).Value = Guid.NewGuid().ToString();
                db.AddParameter(pubCmd, "organization_id", DbTypes.Types.String).Value = orgId;
                db.AddParameter(pubCmd, "exam_series_id", DbTypes.Types.String).Value = req.examseriesid;
                db.AddParameter(pubCmd, "published_by", DbTypes.Types.String).Value = ResolveActor();
                db.AddParameter(pubCmd, "published_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(pubCmd, "remarks", DbTypes.Types.String).Value = req.remarks ?? "";
                await db.ExecuteNonQuery(pubCmd);

                await examAuditService.AppendAsync(db, orgId, "exam_series", req.examseriesid, "PublishResults",
                    req.remarks, after: new { status = series.status });

                await db.CommitTransaction();
                cache?.Invalidate(orgId, CampuszaCache.Exams);
                return new ExamMarkPublishResultsRes { success = true, seriesstatus = series.status };
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task<ExamMarkPublishResultsRes> RevokeResults(ExamMarkPublishResultsReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            if (string.IsNullOrWhiteSpace(req.remarks))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Revocation reason is required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await db.BeginTransaction();
            try
            {
                var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
                if (!caller.isAdmin)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Only administrators can revoke published results.");

                var series = await examSeriesService.GetByIdTransaction(db, orgId, req.examseriesid)
                    ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series not found.");
                if (!string.Equals(series.status, ExamSeriesStatuses.ResultsPublished, StringComparison.OrdinalIgnoreCase))
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Results are not published for this series.");

                examValidationService.EnsureSeriesTransition(series.status, ExamSeriesStatuses.Completed);
                series.status = ExamSeriesStatuses.Completed;
                series.updatedat = DateTime.UtcNow;
                series.updatedby = ResolveActor();
                await UpdateSeriesStatusTransaction(db, series);

                const string revoke = @"
                    UPDATE exam_result_publications SET status = 'Revoked', remarks = COALESCE(@remarks, remarks)
                    WHERE organization_id = @organization_id AND exam_series_id = @exam_series_id AND status = 'Published'";
                var cmd = db.GetCommand(revoke);
                db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
                db.AddParameter(cmd, "exam_series_id", DbTypes.Types.String).Value = req.examseriesid;
                db.AddParameter(cmd, "remarks", DbTypes.Types.String).Value = req.remarks ?? "";
                await db.ExecuteNonQuery(cmd);

                await examAuditService.AppendAsync(db, orgId, "exam_series", req.examseriesid, "RevokeResults",
                    req.remarks, after: new { status = series.status });

                await db.CommitTransaction();
                cache?.Invalidate(orgId, CampuszaCache.Exams);
                return new ExamMarkPublishResultsRes { success = true, seriesstatus = series.status };
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task<ExamStudentResultsRes> GetStudentResults(ExamStudentResultsReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            if (string.IsNullOrWhiteSpace(req.examseriesid) || string.IsNullOrWhiteSpace(req.studentid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series and student are required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            var enrollments = await studentEnrollmentService.SelectWithProfileTransaction(db, new StudentEnrollmentSelectReq
            {
                organizationid = orgId,
                studentid = req.studentid,
                iscurrent = true,
            });
            var enrollment = enrollments.FirstOrDefault()
                ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Student enrollment not found.");

            var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
            if (!caller.isAdmin)
            {
                if (string.Equals(caller.userRole, "parent", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(caller.parentUserId))
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Parent account could not be verified.");
                    await EnsureParentLinkedToStudentTransaction(db, orgId, caller.parentUserId, req.studentid);
                }
                else if (string.Equals(caller.userRole, "student", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(enrollment.studentid, req.studentid, StringComparison.OrdinalIgnoreCase))
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Students may only view their own results.");
                    if (!string.IsNullOrWhiteSpace(caller.studentId)
                        && !string.Equals(caller.studentId, req.studentid, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Students may only view their own results.");
                    }
                }
                else
                {
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Not authorized to view these results.");
                }
            }

            var series = await examSeriesService.GetByIdTransaction(db, orgId, req.examseriesid)
                ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series not found.");

            var published = string.Equals(series.status, ExamSeriesStatuses.ResultsPublished, StringComparison.OrdinalIgnoreCase);
            if (!published && !caller.isAdmin)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Results are not published yet.");

            async Task<ExamStudentResultsRes> BuildPublishedOrAdminResults()
            {
                var refs = await referenceValueService.SelectTransaction(db, new ReferenceValueSelectReq { organizationid = orgId });
                var sessions = await examSessionService.SelectTransaction(db, new ExamSessionSelectReq
                {
                    organizationid = orgId,
                    examseriesid = req.examseriesid,
                    classid = enrollment.classid,
                });

                var marks = await LoadMarksForEnrollmentsTransaction(db, orgId, sessions.Select(s => s.id).ToList(),
                    new[] { enrollment.enrollmentid });

                var subjectNames = await ResolveSubjectNamesTransaction(db, orgId, refs, sessions.Select(s => s.subjectid));
                var subjects = new List<ExamStudentResultSubjectRow>();
                foreach (var session in sessions)
                {
                    marks.TryGetValue(MarkKey(session.id, enrollment.enrollmentid), out var mark);
                    var row = new ExamStudentResultSubjectRow
                    {
                        sessionid = session.id,
                        subjectid = session.subjectid,
                        subjectname = subjectNames.TryGetValue(session.subjectid ?? "", out var sn) ? sn : (session.subjectid ?? ""),
                        maxmarks = session.maxmarks,
                        passingmarks = session.passingmarks,
                        marksobtained = mark?.marksobtained,
                        attendancestatus = mark?.attendancestatus ?? ExamMarkAttendanceStatuses.Pending,
                    };
                    if (published && row.marksobtained.HasValue
                        && string.Equals(row.attendancestatus, ExamMarkAttendanceStatuses.Present, StringComparison.OrdinalIgnoreCase))
                    {
                        row.passed = row.marksobtained.Value >= session.passingmarks;
                    }
                    subjects.Add(row);
                }

                var (totalObtained, totalMax, pct) = ExamResultsCalculator.Summarize(subjects);
                return new ExamStudentResultsRes
                {
                    examseriesid = series.id,
                    examseriesname = series.name,
                    studentid = req.studentid,
                    studentname = ResolveDisplayName(enrollment.firstname, enrollment.lastname, enrollment.fullname, enrollment.email),
                    classid = enrollment.classid ?? "",
                    classname = enrollment.classname ?? "",
                    published = published,
                    subjects = subjects,
                    totalobtained = totalObtained,
                    totalmax = totalMax,
                    percentage = pct,
                };
            }

            if (published && cache != null)
            {
                var suffix = "result:" + req.studentid.Trim() + ":" + req.examseriesid.Trim();
                return await cache.GetOrCreateAsync(orgId, CampuszaCache.Exams, suffix, CampuszaCache.ExamsTtl, BuildPublishedOrAdminResults);
            }

            return await BuildPublishedOrAdminResults();
        }

        public async Task<ExamStudentHistoryRes> GetStudentHistory(ExamStudentHistoryReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            if (string.IsNullOrWhiteSpace(req.studentid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Student is required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
            if (!caller.isAdmin)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Only administrators can view full exam history.");

            await StudentEnrollmentTenantRules.EnsureStudentInOrganizationAsync(db, req.studentid, orgId);

            const string sql = @"
                SELECT
                    COALESCE(se.academic_year, es.academic_year, '') AS academicyear,
                    es.id AS examseriesid,
                    es.name AS examseriesname,
                    COALESCE(se.class_id, '') AS classid,
                    COALESCE(se.class_name, '') AS classname,
                    se.id AS enrollmentid,
                    sess.id AS sessionid,
                    COALESCE(sess.subject_id, '') AS subjectid,
                    COALESCE(sess.max_marks, 0) AS maxmarks,
                    COALESCE(sess.passing_marks, 0) AS passingmarks,
                    m.marks_obtained AS marksobtained,
                    COALESCE(m.attendance_status, 'Pending') AS attendancestatus,
                    es.status AS seriesstatus
                FROM student_enrollments se
                INNER JOIN exam_marks m
                    ON m.organization_id = se.organization_id
                   AND m.student_enrollment_id = se.id
                INNER JOIN exam_sessions sess
                    ON sess.id = m.exam_session_id
                   AND sess.organization_id = se.organization_id
                INNER JOIN exam_series es
                    ON es.id = sess.exam_series_id
                   AND es.organization_id = se.organization_id
                WHERE se.organization_id = @organization_id
                  AND se.student_id = @student_id
                  AND se.is_active = true
                ORDER BY es.start_date DESC NULLS LAST,
                         es.name,
                         sess.exam_date NULLS LAST,
                         sess.subject_id";

            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "student_id", DbTypes.Types.String).Value = req.studentid;

            var refs = await referenceValueService.SelectTransaction(db, new ReferenceValueSelectReq { organizationid = orgId });
            var rawRows = new List<ExamStudentHistoryRow>();
            var subjectIds = new List<string>();
            using (var reader = await db.Execute(cmd))
            {
                while (await reader.ReadAsync())
                {
                    var subjectId = reader["subjectid"]?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(subjectId))
                        subjectIds.Add(subjectId);
                    var seriesStatus = reader["seriesstatus"]?.ToString() ?? "";
                    var published = string.Equals(seriesStatus, ExamSeriesStatuses.ResultsPublished, StringComparison.OrdinalIgnoreCase);
                    decimal? marks = reader["marksobtained"] == DBNull.Value ? null : Convert.ToDecimal(reader["marksobtained"]);
                    var maxMarks = Convert.ToDecimal(reader["maxmarks"]);
                    var passing = Convert.ToDecimal(reader["passingmarks"]);
                    var attendance = reader["attendancestatus"]?.ToString() ?? ExamMarkAttendanceStatuses.Pending;
                    bool? passed = null;
                    if (marks.HasValue
                        && string.Equals(attendance, ExamMarkAttendanceStatuses.Present, StringComparison.OrdinalIgnoreCase))
                    {
                        passed = marks.Value >= passing;
                    }

                    rawRows.Add(new ExamStudentHistoryRow
                    {
                        academicyear = reader["academicyear"]?.ToString() ?? "",
                        examseriesid = reader["examseriesid"]?.ToString() ?? "",
                        examseriesname = reader["examseriesname"]?.ToString() ?? "",
                        classid = reader["classid"]?.ToString() ?? "",
                        classname = reader["classname"]?.ToString() ?? "",
                        enrollmentid = reader["enrollmentid"]?.ToString() ?? "",
                        sessionid = reader["sessionid"]?.ToString() ?? "",
                        subjectid = subjectId,
                        maxmarks = maxMarks,
                        passingmarks = passing,
                        marksobtained = marks,
                        attendancestatus = attendance,
                        passed = passed,
                        published = published,
                        seriesstatus = seriesStatus,
                    });
                }
            }

            var subjectNames = await ResolveSubjectNamesTransaction(db, orgId, refs, subjectIds);
            foreach (var row in rawRows)
            {
                row.subjectname = subjectNames.TryGetValue(row.subjectid ?? "", out var sn)
                    ? sn
                    : (row.subjectid ?? "");
            }

            return new ExamStudentHistoryRes
            {
                studentid = req.studentid,
                rows = rawRows,
            };
        }

        public async Task<ExamClassResultsSummaryRes> GetClassResultsSummary(ExamClassResultsSummaryReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
            if (!caller.isAdmin)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Only administrators can view class result summaries.");

            var series = await examSeriesService.GetByIdTransaction(db, orgId, req.examseriesid)
                ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series not found.");

            var register = await BuildRegisterResponseTransaction(db, orgId, req.examseriesid, req.classid);
            return new ExamClassResultsSummaryRes
            {
                examseriesid = req.examseriesid,
                classid = req.classid,
                classname = register.classname,
                marksstatus = register.marksstatus,
                resultspublished = string.Equals(series.status, ExamSeriesStatuses.ResultsPublished, StringComparison.OrdinalIgnoreCase),
                students = register.students,
                sessions = register.sessions,
            };
        }

        public async Task<ExamHallTicketRes> GetHallTicket(ExamHallTicketReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            var sessions = await examSessionService.SelectTransaction(db, new ExamSessionSelectReq
            {
                organizationid = orgId,
                id = req.examsessionid,
            });
            var session = sessions.FirstOrDefault()
                ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Exam session not found.");
            if (!string.Equals(session.status, ExamSessionStatuses.Published, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(session.status, ExamSessionStatuses.InProgress, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(session.status, ExamSessionStatuses.Completed, StringComparison.OrdinalIgnoreCase))
            {
                throw new AppException(AppException.ErrorCodes.BadRequest, "Hall ticket is available only for published exam sessions.");
            }

            var series = await examSeriesService.GetByIdTransaction(db, orgId, session.examseriesid)
                ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series not found.");

            var profiles = await studentEnrollmentService.SelectWithProfileTransaction(db, new StudentEnrollmentSelectReq
            {
                organizationid = orgId,
                id = req.studentenrollmentid,
            });
            var profile = profiles.FirstOrDefault()
                ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Enrollment not found.");

            var refs = await referenceValueService.SelectTransaction(db, new ReferenceValueSelectReq { organizationid = orgId });
            var seats = await examSeatingService.SelectTransaction(db, orgId, req.examsessionid);
            var seat = seats.FirstOrDefault(s =>
                string.Equals(s.studentenrollmentid, req.studentenrollmentid, StringComparison.OrdinalIgnoreCase));
            var subjectNames = await ResolveSubjectNamesTransaction(db, orgId, refs, new[] { session.subjectid });

            return new ExamHallTicketRes
            {
                studentname = ResolveDisplayName(profile.firstname, profile.lastname, profile.fullname, profile.email),
                classname = profile.classname ?? "",
                rollnumber = profile.rollnumber,
                admissionnumber = profile.admissionnumber ?? "",
                seriesname = series.name,
                subjectname = subjectNames.TryGetValue(session.subjectid ?? "", out var sn) ? sn : (session.subjectid ?? ""),
                examdate = session.examdate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                starttime = FormatTime(session.starttime),
                endtime = FormatTime(session.endtime),
                roomname = seat?.roomname ?? "",
                seatlabel = seat?.seatlabel ?? "",
                instructions = session.instructions ?? series.instructions ?? "",
            };
        }

        public async Task<ExamValidationResult> ValidateResultsPublication(ExamMarkPublishResultsReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            return await ValidateResultsPublicationTransaction(db, orgId, req.examseriesid);
        }

        public async Task<ExamMarkPendingApprovalsRes> ListPendingApprovals(ExamMarkPendingApprovalsReq req)
        {
            var orgId = await organizationIdResolver.RequireAsync(req.organizationid, req.email ?? "");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var caller = await ResolveCallerContextTransaction(db, orgId, req.email);
            if (!caller.isAdmin)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Only administrators can view mark approvals.");

            const string sql = @"
                SELECT r.exam_series_id, ser.name AS series_name, r.class_id,
                       COALESCE(NULLIF(TRIM(c.name), ''), TRIM(CONCAT(COALESCE(c.grade, ''), '-', COALESCE(c.section, '')))) AS class_name,
                       r.marks_status
                FROM exam_class_mark_registers r
                INNER JOIN exam_series ser ON ser.id = r.exam_series_id AND ser.organization_id = r.organization_id
                LEFT JOIN classes c ON c.id = r.class_id AND c.organization_id = r.organization_id
                WHERE r.organization_id = @organization_id
                  AND lower(r.marks_status) = lower(@status)
                  AND ser.is_active = true
                  AND lower(ser.status) NOT IN ('cancelled')
                ORDER BY ser.end_date DESC, class_name";
            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "status", DbTypes.Types.String).Value = ExamMarksWorkflowStatuses.Submitted;
            var items = new List<ExamMarkPendingApprovalRow>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                items.Add(new ExamMarkPendingApprovalRow
                {
                    examseriesid = reader["exam_series_id"]?.ToString() ?? "",
                    seriesname = reader["series_name"]?.ToString() ?? "",
                    classid = reader["class_id"]?.ToString() ?? "",
                    classname = reader["class_name"]?.ToString() ?? "Class",
                    marksstatus = reader["marks_status"]?.ToString() ?? ExamMarksWorkflowStatuses.Submitted,
                });
            }
            return new ExamMarkPendingApprovalsRes { items = items };
        }

        private async Task AutoApproveCompleteRegistersForPublishTransaction(
            IDb db, string orgId, string seriesId, string actor)
        {
            var classIds = await LoadDistinctClassIdsForSeriesTransaction(db, orgId, seriesId);
            foreach (var classId in classIds)
            {
                ExamMarkGetRegisterRes grid;
                try
                {
                    grid = await BuildRegisterResponseTransaction(db, orgId, seriesId, classId);
                }
                catch
                {
                    continue;
                }

                if (grid.students.Count == 0)
                    continue;

                var complete = grid.students.All(student =>
                    student.cells.All(cell =>
                        ExamMarkRules.IsMarkCellCompleteForSubmit(cell.attendancestatus, cell.marksobtained)));
                if (!complete)
                    continue;

                var register = await LoadRegisterTransaction(db, orgId, seriesId, classId);
                if (register == null)
                {
                    await InsertRegisterDraftTransaction(db, orgId, seriesId, classId, actor);
                    register = await LoadRegisterTransaction(db, orgId, seriesId, classId);
                }

                if (register == null)
                    continue;

                if (string.Equals(register.marksstatus, ExamMarksWorkflowStatuses.Approved, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (string.Equals(register.marksstatus, ExamMarksWorkflowStatuses.Draft, StringComparison.OrdinalIgnoreCase))
                {
                    await UpdateRegisterStatusTransaction(db, orgId, seriesId, classId,
                        ExamMarksWorkflowStatuses.Submitted, actor, submitted: true);
                }

                await UpdateRegisterStatusTransaction(db, orgId, seriesId, classId,
                    ExamMarksWorkflowStatuses.Approved, actor, approved: true);
                await examAuditService.AppendAsync(db, orgId, "exam_class_mark_register",
                    RegisterKey(seriesId, classId), "AutoApproveOnPublish");
            }
        }

        private async Task<string> ResolveClassLabelTransaction(IDb db, string orgId, string classId)
        {
            var cls = (await classService.SelectTransaction(db, new ClassSelectReq { organizationid = orgId, id = classId }))
                .FirstOrDefault();
            if (cls == null)
                return "this class";
            var name = (cls.name ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(name))
                return name;
            var grade = (cls.grade ?? "").Trim();
            var section = (cls.section ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(grade) || !string.IsNullOrWhiteSpace(section))
                return string.Join("-", new[] { grade, section }.Where(x => !string.IsNullOrWhiteSpace(x)));
            return "this class";
        }

        private async Task<ExamValidationResult> ValidateResultsPublicationTransaction(IDb db, string orgId, string seriesId)
        {
            var result = new ExamValidationResult();
            var classIds = await LoadDistinctClassIdsForSeriesTransaction(db, orgId, seriesId);
            foreach (var classId in classIds)
            {
                var classLabel = await ResolveClassLabelTransaction(db, orgId, classId);
                var register = await LoadRegisterTransaction(db, orgId, seriesId, classId);
                if (register == null)
                {
                    result.errors.Add(
                        $"{classLabel} — marks are not saved yet. Open Marks, enter scores, then try Publish again.");
                    continue;
                }

                if (!string.Equals(register.marksstatus, ExamMarksWorkflowStatuses.Approved, StringComparison.OrdinalIgnoreCase))
                {
                    var status = (register.marksstatus ?? "Draft").Trim();
                    if (string.Equals(status, ExamMarksWorkflowStatuses.Draft, StringComparison.OrdinalIgnoreCase))
                    {
                        result.errors.Add(
                            $"{classLabel} — marks are still a draft. Complete every student, click Submit register (or Publish again to auto-approve), then publish results.");
                    }
                    else if (string.Equals(status, ExamMarksWorkflowStatuses.Submitted, StringComparison.OrdinalIgnoreCase))
                    {
                        result.errors.Add(
                            $"{classLabel} — marks are waiting for approval. Open Approvals or Marks and click Approve, then publish.");
                    }
                    else
                    {
                        result.errors.Add(
                            $"{classLabel} — marks are not approved yet. Approve this class register, then publish.");
                    }
                    continue;
                }

                var grid = await BuildRegisterResponseTransaction(db, orgId, seriesId, classId);
                foreach (var student in grid.students)
                {
                    foreach (var cell in student.cells)
                    {
                        if (!ExamMarkRules.IsMarkCellCompleteForSubmit(cell.attendancestatus, cell.marksobtained))
                            result.errors.Add(
                                $"{grid.classname} — {student.studentname} is missing attendance or marks. Fill every cell, then publish.");
                    }
                }
            }

            if (classIds.Count == 0)
                result.errors.Add("This exam series has no class sessions yet. Add exam dates for at least one class, then publish.");

            return result;
        }

        private async Task<ExamMarkGetRegisterRes> BuildRegisterResponseTransaction(IDb db, string orgId, string seriesId, string classId)
        {
            var series = await examSeriesService.GetByIdTransaction(db, orgId, seriesId)
                ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Exam series not found.");
            var cls = (await classService.SelectTransaction(db, new ClassSelectReq { organizationid = orgId, id = classId }))
                .FirstOrDefault()
                ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Class not found.");

            var register = await LoadRegisterTransaction(db, orgId, seriesId, classId);
            var refs = await referenceValueService.SelectTransaction(db, new ReferenceValueSelectReq { organizationid = orgId });
            var sessions = await examSessionService.SelectTransaction(db, new ExamSessionSelectReq
            {
                organizationid = orgId,
                examseriesid = seriesId,
                classid = classId,
            });

            var subjectNames = await ResolveSubjectNamesTransaction(db, orgId, refs, sessions.Select(s => s.subjectid));
            var sessionColumns = sessions.Select(s => new ExamMarkRegisterSessionColumn
            {
                sessionid = s.id,
                subjectid = s.subjectid,
                subjectname = subjectNames.TryGetValue(s.subjectid ?? "", out var sn) ? sn : (s.subjectid ?? ""),
                maxmarks = s.maxmarks,
                passingmarks = s.passingmarks,
                examdate = s.examdate == DateTime.MinValue ? "" : s.examdate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            }).ToList();

            var profiles = await studentEnrollmentService.SelectWithProfileTransaction(db, new StudentEnrollmentSelectReq
            {
                organizationid = orgId,
                classid = classId,
                iscurrent = true,
            });

            var marks = await LoadMarksForEnrollmentsTransaction(db, orgId, sessions.Select(s => s.id).ToList(),
                profiles.Select(p => p.enrollmentid ?? "").Where(id => !string.IsNullOrWhiteSpace(id)));

            var students = profiles
                .OrderBy(p => p.rollnumber ?? int.MaxValue)
                .ThenBy(p => p.fullname, StringComparer.OrdinalIgnoreCase)
                .Select(p =>
                {
                    var enrollmentId = p.enrollmentid ?? "";
                    var cells = sessions.Select(s =>
                    {
                        marks.TryGetValue(MarkKey(s.id, enrollmentId), out var mark);
                        return new ExamMarkRegisterCellOut
                        {
                            sessionid = s.id,
                            enrollmentid = enrollmentId,
                            marksobtained = mark?.marksobtained,
                            attendancestatus = mark?.attendancestatus ?? ExamMarkAttendanceStatuses.Pending,
                            remarks = mark?.remarks ?? "",
                            updatedat = mark?.updatedat,
                        };
                    }).ToList();
                    return new ExamMarkRegisterStudentRow
                    {
                        enrollmentid = enrollmentId,
                        studentid = p.studentid ?? "",
                        rollnumber = p.rollnumber,
                        studentname = ResolveDisplayName(p.firstname, p.lastname, p.fullname, p.email),
                        classname = p.classname ?? cls.name,
                        cells = cells,
                    };
                }).ToList();

            return new ExamMarkGetRegisterRes
            {
                examseriesid = seriesId,
                examseriesname = series.name,
                classid = classId,
                classname = cls.name,
                marksstatus = register?.marksstatus ?? ExamMarksWorkflowStatuses.Draft,
                submittedat = register?.submittedat,
                submittedby = register?.submittedby ?? "",
                approvedat = register?.approvedat,
                approvedby = register?.approvedby ?? "",
                sessions = sessionColumns,
                students = students,
            };
        }

        private async Task<Dictionary<string, ExamMark>> LoadMarksForEnrollmentsTransaction(
            IDb db, string orgId, IReadOnlyList<string> sessionIds, IEnumerable<string> enrollmentIds)
        {
            var result = new Dictionary<string, ExamMark>(StringComparer.OrdinalIgnoreCase);
            var sessionList = sessionIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var enrollList = enrollmentIds.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (sessionList.Count == 0 || enrollList.Count == 0)
                return result;

            foreach (var sessionId in sessionList)
            {
                foreach (var enrollmentId in enrollList)
                {
                    const string query = @"
                        SELECT id, organization_id, exam_session_id, student_enrollment_id,
                               marks_obtained, attendance_status, remarks, entered_by, entered_at, updated_at, updated_by
                        FROM exam_marks
                        WHERE organization_id = @organization_id
                          AND exam_session_id = @exam_session_id
                          AND student_enrollment_id = @student_enrollment_id
                        LIMIT 1";
                    var cmd = db.GetCommand(query);
                    db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
                    db.AddParameter(cmd, "exam_session_id", DbTypes.Types.String).Value = sessionId;
                    db.AddParameter(cmd, "student_enrollment_id", DbTypes.Types.String).Value = enrollmentId;
                    using var reader = await db.Execute(cmd);
                    if (!await reader.ReadAsync())
                        continue;
                    var mark = ReadMark(reader);
                    result[MarkKey(mark.examsessionid, mark.studentenrollmentid)] = mark;
                }
            }
            return result;
        }

        private static ExamMark ReadMark(DbDataReader reader)
        {
            return new ExamMark
            {
                id = reader["id"]?.ToString() ?? "",
                organizationid = reader["organization_id"]?.ToString() ?? "",
                examsessionid = reader["exam_session_id"]?.ToString() ?? "",
                studentenrollmentid = reader["student_enrollment_id"]?.ToString() ?? "",
                marksobtained = reader["marks_obtained"] == DBNull.Value ? null : Convert.ToDecimal(reader["marks_obtained"]),
                attendancestatus = reader["attendance_status"]?.ToString() ?? ExamMarkAttendanceStatuses.Pending,
                remarks = reader["remarks"]?.ToString() ?? "",
                enteredby = reader["entered_by"]?.ToString() ?? "",
                enteredat = reader["entered_at"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["entered_at"]),
                updatedat = reader["updated_at"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["updated_at"]),
                updatedby = reader["updated_by"]?.ToString() ?? "",
            };
        }

        private sealed class RegisterRow
        {
            public string marksstatus { get; set; } = ExamMarksWorkflowStatuses.Draft;
            public DateTime? submittedat { get; set; }
            public string submittedby { get; set; } = "";
            public DateTime? approvedat { get; set; }
            public string approvedby { get; set; } = "";
        }

        private async Task<RegisterRow?> LoadRegisterTransaction(IDb db, string orgId, string seriesId, string classId)
        {
            const string select = @"
                SELECT marks_status, submitted_at, submitted_by, approved_at, approved_by
                FROM exam_class_mark_registers
                WHERE organization_id = @organization_id AND exam_series_id = @exam_series_id AND class_id = @class_id";
            var selCmd = db.GetCommand(select);
            db.AddParameter(selCmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(selCmd, "exam_series_id", DbTypes.Types.String).Value = seriesId;
            db.AddParameter(selCmd, "class_id", DbTypes.Types.String).Value = classId;
            using var reader = await db.Execute(selCmd);
            if (!await reader.ReadAsync())
                return null;
            return new RegisterRow
            {
                marksstatus = reader["marks_status"]?.ToString() ?? ExamMarksWorkflowStatuses.Draft,
                submittedat = reader["submitted_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["submitted_at"]),
                submittedby = reader["submitted_by"]?.ToString() ?? "",
                approvedat = reader["approved_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["approved_at"]),
                approvedby = reader["approved_by"]?.ToString() ?? "",
            };
        }

        private async Task InsertRegisterDraftTransaction(IDb db, string orgId, string seriesId, string classId, string actor)
        {
            const string insert = @"
                INSERT INTO exam_class_mark_registers (
                    id, organization_id, exam_series_id, class_id, marks_status, updated_at, updated_by
                ) VALUES (
                    @id, @organization_id, @exam_series_id, @class_id, @marks_status, @updated_at, @updated_by
                )";
            var ins = db.GetCommand(insert);
            db.AddParameter(ins, "id", DbTypes.Types.String).Value = Guid.NewGuid().ToString();
            db.AddParameter(ins, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(ins, "exam_series_id", DbTypes.Types.String).Value = seriesId;
            db.AddParameter(ins, "class_id", DbTypes.Types.String).Value = classId;
            db.AddParameter(ins, "marks_status", DbTypes.Types.String).Value = ExamMarksWorkflowStatuses.Draft;
            db.AddParameter(ins, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(ins, "updated_by", DbTypes.Types.String).Value = actor;
            await db.ExecuteNonQuery(ins);
        }

        private async Task UpdateRegisterStatusTransaction(
            IDb db, string orgId, string seriesId, string classId, string status, string actor,
            bool submitted = false, bool approved = false, bool resetWorkflow = false)
        {
            var sql = @"
                UPDATE exam_class_mark_registers SET
                    marks_status = @marks_status,
                    updated_at = @updated_at,
                    updated_by = @updated_by";
            if (submitted)
                sql += ", submitted_at = @submitted_at, submitted_by = @submitted_by";
            if (approved)
                sql += ", approved_at = @approved_at, approved_by = @approved_by";
            if (resetWorkflow)
                sql += ", submitted_at = NULL, submitted_by = NULL, approved_at = NULL, approved_by = NULL";
            sql += @"
                WHERE organization_id = @organization_id AND exam_series_id = @exam_series_id AND class_id = @class_id";

            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "marks_status", DbTypes.Types.String).Value = status;
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "updated_by", DbTypes.Types.String).Value = actor;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "exam_series_id", DbTypes.Types.String).Value = seriesId;
            db.AddParameter(cmd, "class_id", DbTypes.Types.String).Value = classId;
            if (submitted)
            {
                db.AddParameter(cmd, "submitted_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "submitted_by", DbTypes.Types.String).Value = actor;
            }
            if (approved)
            {
                db.AddParameter(cmd, "approved_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "approved_by", DbTypes.Types.String).Value = actor;
            }
            await db.ExecuteNonQuery(cmd);
        }

        private static void EnsureRegisterEditable(RegisterRow? register, bool isAdmin, bool allowSubmittedAdminEdit)
        {
            if (register == null)
                return;
            if (string.Equals(register.marksstatus, ExamMarksWorkflowStatuses.Approved, StringComparison.OrdinalIgnoreCase))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Approved mark registers cannot be edited. Reopen with a reason first.");
            if (string.Equals(register.marksstatus, ExamMarksWorkflowStatuses.Submitted, StringComparison.OrdinalIgnoreCase)
                && !allowSubmittedAdminEdit)
            {
                throw new AppException(AppException.ErrorCodes.BadRequest, "Submitted mark registers cannot be edited.");
            }
        }

        private async Task<List<string>> LoadDistinctClassIdsForSeriesTransaction(IDb db, string orgId, string seriesId)
        {
            const string query = @"
                SELECT DISTINCT esc.class_id
                FROM exam_session_classes esc
                INNER JOIN exam_sessions es ON es.id = esc.exam_session_id AND es.organization_id = esc.organization_id
                WHERE esc.organization_id = @organization_id AND es.exam_series_id = @exam_series_id";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "exam_series_id", DbTypes.Types.String).Value = seriesId;
            var list = new List<string>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                var id = reader["class_id"]?.ToString();
                if (!string.IsNullOrWhiteSpace(id))
                    list.Add(id);
            }
            return list;
        }

        private async Task UpdateSeriesStatusTransaction(IDb db, ExamSeries series)
        {
            const string query = @"
                UPDATE exam_series SET status = @status, updated_at = @updated_at, updated_by = @updated_by
                WHERE organization_id = @organization_id AND id = @id";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "status", DbTypes.Types.String).Value = series.status;
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = series.updatedat;
            db.AddParameter(cmd, "updated_by", DbTypes.Types.String).Value = series.updatedby;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = series.organizationid;
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = series.id;
            await db.ExecuteNonQuery(cmd);
        }

        private async Task EnsureCanViewRegisterTransaction(IDb db, string orgId, string classId, CallerContext caller)
        {
            if (caller.isAdmin)
                return;

            var cls = (await classService.SelectTransaction(db, new ClassSelectReq { organizationid = orgId, id = classId }))
                .FirstOrDefault()
                ?? throw new AppException(AppException.ErrorCodes.BadRequest, "Class not found.");
            var staffCtx = await LoadStaffEditContextTransaction(db, orgId, caller, cls);
            if (staffCtx.staff == null)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Staff profile required.");

            var assigned = await classService.GetTeachingClassesForStaff(new ClassAssignedToStaffReq
            {
                organizationid = orgId,
                staffid = staffCtx.staff.id,
            });
            if (!assigned.Any(c => string.Equals(c.id, classId, StringComparison.OrdinalIgnoreCase))
                && !staffCtx.scheduleRows.Any(r => string.Equals(r.classid, classId, StringComparison.OrdinalIgnoreCase)))
            {
                throw new AppException(AppException.ErrorCodes.BadRequest, "Not authorized for this class register.");
            }
        }

        private sealed class CallerContext
        {
            public bool isAdmin { get; set; }
            public string? studentId { get; set; }
            public string? staffId { get; set; }
            public string? parentUserId { get; set; }
            public string userEmail { get; set; } = "";
            public string userRole { get; set; } = "";
        }

        private sealed class StaffEditContext
        {
            public Staff? staff { get; set; }
            public bool isClassTeacherOrMentor { get; set; }
            public List<StaffSchedule> scheduleRows { get; set; } = new();

            public bool teachesSubject(string subjectId, string classId) =>
                scheduleRows.Any(r =>
                    string.Equals(r.classid, classId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(r.subjectid, subjectId, StringComparison.OrdinalIgnoreCase));
        }

        private async Task<StaffEditContext> LoadStaffEditContextTransaction(IDb db, string orgId, CallerContext caller, Class cls)
        {
            var ctx = new StaffEditContext();
            if (caller.isAdmin)
                return ctx;

            if (!string.IsNullOrWhiteSpace(caller.staffId))
            {
                var byId = await staffService.SelectTransaction(db, new StaffSelectReq
                {
                    organizationid = orgId,
                    id = caller.staffId,
                });
                ctx.staff = byId.FirstOrDefault();
            }

            if (ctx.staff == null)
            {
                var staffRows = await staffService.SelectTransaction(db, new StaffSelectReq { organizationid = orgId });
                ctx.staff = staffRows.FirstOrDefault(s =>
                    string.Equals(s.email?.Trim(), caller.userEmail.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            if (ctx.staff == null)
            {
                var roleHint = string.IsNullOrWhiteSpace(caller.userEmail)
                    ? "Sign in again so your email is sent with the request."
                    : "Ensure users.role is admin or admin_staff for full register access, or add a matching staff profile for staff users.";
                throw new AppException(AppException.ErrorCodes.BadRequest,
                    $"Staff profile not found for this user. {roleHint}");
            }

            ctx.isClassTeacherOrMentor =
                string.Equals(cls.classteacherid, ctx.staff.id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(cls.assistantmentorid, ctx.staff.id, StringComparison.OrdinalIgnoreCase);

            const string sched = @"
                SELECT id, staff_id, subject_id, class_id FROM staff_schedules
                WHERE organization_id = @organization_id AND staff_id = @staff_id AND is_active = true";
            var cmd = db.GetCommand(sched);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "staff_id", DbTypes.Types.String).Value = ctx.staff.id;
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                ctx.scheduleRows.Add(new StaffSchedule
                {
                    id = reader["id"]?.ToString() ?? "",
                    staffid = reader["staff_id"]?.ToString() ?? "",
                    subjectid = reader["subject_id"]?.ToString() ?? "",
                    classid = reader["class_id"]?.ToString() ?? "",
                });
            }
            return ctx;
        }

        private async Task<CallerContext> ResolveCallerContextTransaction(IDb db, string orgId, string? email)
        {
            var ctx = new CallerContext
            {
                userEmail = email?.Trim() ?? requeststate.usercontext?.useremail?.Trim() ?? "",
            };

            var campusUser = await LoadCampuszaUserByEmailTransaction(db, ctx.userEmail);
            if (campusUser != null)
            {
                if (string.IsNullOrWhiteSpace(ctx.userEmail))
                    ctx.userEmail = campusUser.email ?? "";

                ctx.isAdmin = ExamMarkAccess.IsAdminRole(campusUser.role);
                ctx.userRole = campusUser.role ?? "";

                if (!ctx.isAdmin
                    && !string.IsNullOrWhiteSpace(orgId)
                    && !string.IsNullOrWhiteSpace(campusUser.organizationId)
                    && !string.Equals(campusUser.organizationId.Trim(), orgId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new AppException(AppException.ErrorCodes.BadRequest, "User does not belong to this organization.");
                }

                if (!ctx.isAdmin && string.Equals(campusUser.role, "staff", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrWhiteSpace(campusUser.profileId))
                        ctx.staffId = campusUser.profileId.Trim();
                    else
                    {
                        var resolvedStaffId = await ResolveStaffIdByEmailTransaction(db, orgId, ctx.userEmail);
                        if (!string.IsNullOrWhiteSpace(resolvedStaffId))
                            ctx.staffId = resolvedStaffId;
                    }
                }

                if (!ctx.isAdmin && string.Equals(campusUser.role, "student", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(campusUser.profileId))
                {
                    ctx.studentId = campusUser.profileId.Trim();
                }

                if (!ctx.isAdmin && string.Equals(campusUser.role, "parent", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(campusUser.profileId))
                {
                    ctx.parentUserId = campusUser.profileId.Trim();
                }

                return ctx;
            }

            if (!string.IsNullOrWhiteSpace(ctx.userEmail))
            {
                var resolvedStaffId = await ResolveStaffIdByEmailTransaction(db, orgId, ctx.userEmail);
                if (!string.IsNullOrWhiteSpace(resolvedStaffId))
                    ctx.staffId = resolvedStaffId;
            }

            return ctx;
        }

        private sealed class CampuszaUserRow
        {
            public string email { get; set; } = "";
            public string role { get; set; } = "";
            public string organizationId { get; set; } = "";
            public string profileId { get; set; } = "";
        }

        private static async Task EnsureParentLinkedToStudentTransaction(IDb db, string orgId, string parentUserId, string studentId)
        {
            const string sql = @"
                SELECT 1 FROM parent_student_links
                WHERE organization_id = @organization_id
                  AND parent_user_id = @parent_user_id
                  AND student_id = @student_id
                  AND lower(status) = 'active'
                LIMIT 1";
            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "parent_user_id", DbTypes.Types.String).Value = parentUserId;
            db.AddParameter(cmd, "student_id", DbTypes.Types.String).Value = studentId;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                throw new AppException(AppException.ErrorCodes.BadRequest, "You are not authorized for this student.");
        }

        private static async Task<CampuszaUserRow?> LoadCampuszaUserByEmailTransaction(IDb db, string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return null;

            const string query = @"
                SELECT email, role, organization_id, profile_id
                FROM users
                WHERE LOWER(TRIM(email)) = LOWER(TRIM(@email))
                  AND is_active = true
                LIMIT 1";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = email.Trim();
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                return null;
            return new CampuszaUserRow
            {
                email = reader["email"]?.ToString() ?? "",
                role = reader["role"]?.ToString() ?? "",
                organizationId = reader["organization_id"]?.ToString() ?? "",
                profileId = reader["profile_id"]?.ToString() ?? "",
            };
        }

        private static async Task<string> ResolveStaffIdByEmailTransaction(IDb db, string orgId, string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return "";

            const string query = @"
                SELECT id FROM staff
                WHERE organization_id = @organization_id
                  AND LOWER(TRIM(email)) = LOWER(TRIM(@email))
                  AND is_active = true
                LIMIT 1";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = email.Trim();
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                return "";
            return reader["id"]?.ToString() ?? "";
        }

        private async Task<DateTime?> GetMarkUpdatedAtTransaction(IDb db, string orgId, string sessionId, string enrollmentId)
        {
            const string query = @"
                SELECT updated_at FROM exam_marks
                WHERE organization_id = @organization_id
                  AND exam_session_id = @exam_session_id
                  AND student_enrollment_id = @student_enrollment_id";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "exam_session_id", DbTypes.Types.String).Value = sessionId;
            db.AddParameter(cmd, "student_enrollment_id", DbTypes.Types.String).Value = enrollmentId;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                return null;
            return reader["updated_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["updated_at"]);
        }

        private async Task UpsertMarkTransaction(
            IDb db, string orgId, ExamSession session, string enrollmentId,
            ExamMarkRegisterCell cell, string actor, DateTime now)
        {
            const string query = @"
                INSERT INTO exam_marks (
                    id, organization_id, exam_session_id, student_enrollment_id,
                    marks_obtained, attendance_status, remarks,
                    entered_by, entered_at, updated_at, updated_by
                ) VALUES (
                    @id, @organization_id, @exam_session_id, @student_enrollment_id,
                    @marks_obtained, @attendance_status, @remarks,
                    @entered_by, @entered_at, @updated_at, @updated_by
                )
                ON CONFLICT (organization_id, exam_session_id, student_enrollment_id)
                DO UPDATE SET
                    marks_obtained = EXCLUDED.marks_obtained,
                    attendance_status = EXCLUDED.attendance_status,
                    remarks = EXCLUDED.remarks,
                    updated_at = EXCLUDED.updated_at,
                    updated_by = EXCLUDED.updated_by";

            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = Guid.NewGuid().ToString();
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "exam_session_id", DbTypes.Types.String).Value = session.id;
            db.AddParameter(cmd, "student_enrollment_id", DbTypes.Types.String).Value = enrollmentId;
            db.AddParameter(cmd, "marks_obtained", DbTypes.Types.Decimal).Value =
                cell.marksobtained.HasValue ? cell.marksobtained.Value : DBNull.Value;
            db.AddParameter(cmd, "attendance_status", DbTypes.Types.String).Value =
                cell.attendancestatus ?? ExamMarkAttendanceStatuses.Pending;
            db.AddParameter(cmd, "remarks", DbTypes.Types.String).Value = cell.remarks ?? "";
            db.AddParameter(cmd, "entered_by", DbTypes.Types.String).Value = actor;
            db.AddParameter(cmd, "entered_at", DbTypes.Types.DateTime).Value = now;
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = now;
            db.AddParameter(cmd, "updated_by", DbTypes.Types.String).Value = actor;
            await db.ExecuteNonQuery(cmd);
        }

        private static string RegisterKey(string seriesId, string classId) => $"{seriesId}:{classId}";
        private static string MarkKey(string sessionId, string enrollmentId) => $"{sessionId}|{enrollmentId}";

        private static string ResolveRefName(List<ReferenceValue> refs, string category, string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return "";
            var match = refs.FirstOrDefault(r =>
                string.Equals(r.category, category, StringComparison.OrdinalIgnoreCase)
                && string.Equals(r.id, id, StringComparison.OrdinalIgnoreCase));
            return match?.name ?? id;
        }

        /// <summary>
        /// School subjects live in reference_values; college subjects are course_subjects rows (UUID ids).
        /// </summary>
        private async Task<Dictionary<string, string>> ResolveSubjectNamesTransaction(
            IDb db,
            string orgId,
            List<ReferenceValue> refs,
            IEnumerable<string?> subjectIds)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var missing = new List<string>();
            foreach (var raw in subjectIds)
            {
                var id = (raw ?? "").Trim();
                if (string.IsNullOrWhiteSpace(id) || result.ContainsKey(id)) continue;
                var fromRef = refs.FirstOrDefault(r =>
                    string.Equals(r.category, "subject", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(r.id, id, StringComparison.OrdinalIgnoreCase));
                if (fromRef != null && !string.IsNullOrWhiteSpace(fromRef.name))
                {
                    result[id] = fromRef.name;
                    continue;
                }
                missing.Add(id);
            }

            if (missing.Count == 0) return result;

            var ids = missing.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var placeholders = string.Join(", ", ids.Select((_, i) => $"@sid{i}"));
            var query = $@"
                SELECT id, subject_name
                FROM course_subjects
                WHERE organization_id = @organization_id
                  AND id IN ({placeholders})";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            for (var i = 0; i < ids.Count; i++)
                db.AddParameter(cmd, $"sid{i}", DbTypes.Types.String).Value = ids[i];
            using (var reader = await db.Execute(cmd))
            {
                while (await reader.ReadAsync())
                {
                    var id = reader["id"]?.ToString() ?? "";
                    var name = reader["subject_name"]?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name))
                        result[id] = name;
                }
            }

            foreach (var id in missing)
            {
                if (!result.ContainsKey(id))
                    result[id] = id;
            }
            return result;
        }

        private static string ResolveDisplayName(string? first, string? last, string? full, string? email)
        {
            if (!string.IsNullOrWhiteSpace(full)) return full.Trim();
            var combined = $"{first} {last}".Trim();
            return string.IsNullOrWhiteSpace(combined) ? email ?? "" : combined;
        }

        private static string FormatTime(TimeSpan time) =>
            DateTime.Today.Add(time).ToString("h:mm tt", CultureInfo.InvariantCulture);

        private string ResolveActor()
        {
            var id = requeststate.usercontext?.userid ?? -1;
            return id > 0 ? id.ToString(CultureInfo.InvariantCulture) : "system";
        }
    }
}
