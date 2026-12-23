using Campusza.Models;
using Campusza.Models.Campusza;
using Campusza.Utils;
using System.Data.Common;
using System.Globalization;

namespace Campusza.Services.Campusza
{
    public class SchoolNoticeService
    {
        private static readonly SemaphoreSlim SchemaLock = new(1, 1);
        private static volatile bool _classColumnsEnsured;
        private static volatile bool _studentIdColumnChecked;
        private static volatile bool _studentIdColumnExists;

        private readonly IDbProvider dbprovider;
        private readonly IQueryBuilderProvider querybuilderprovider;
        private readonly RequestState requeststate;
        private readonly TermService termService;
        private readonly SchoolCalendarService schoolCalendarService;
        private readonly CampuszaCache? cache;

        public SchoolNoticeService(
            IDbProvider dbprovider,
            IQueryBuilderProvider querybuilderprovider,
            RequestState requeststate,
            TermService termService,
            SchoolCalendarService schoolCalendarService,
            CampuszaCache? cache = null)
        {
            this.dbprovider = dbprovider;
            this.querybuilderprovider = querybuilderprovider;
            this.requeststate = requeststate;
            this.termService = termService;
            this.schoolCalendarService = schoolCalendarService;
            this.cache = cache;
        }

        private static async Task EnsureClassColumnsAsync(IDb db)
        {
            if (_classColumnsEnsured)
                return;

            await SchemaLock.WaitAsync();
            try
            {
                if (_classColumnsEnsured)
                    return;
                var cmd = db.GetCommand(@"
                    ALTER TABLE school_notices ADD COLUMN IF NOT EXISTS class_id text NOT NULL DEFAULT '';
                    ALTER TABLE school_notices ADD COLUMN IF NOT EXISTS class_name text NOT NULL DEFAULT '';");
                await db.ExecuteNonQuery(cmd);
                _classColumnsEnsured = true;
            }
            catch
            {
                _classColumnsEnsured = true;
            }
            finally
            {
                SchemaLock.Release();
            }
        }

        private async Task EnsureStudentIdColumnCheckAsync(IDb db)
        {
            if (_studentIdColumnChecked) return;
            await SchemaLock.WaitAsync();
            try
            {
                if (_studentIdColumnChecked) return;
                var cmd = db.GetCommand(@"
                    SELECT column_name 
                    FROM information_schema.columns 
                    WHERE table_name = 'school_notices' 
                      AND column_name = 'student_id'
                    LIMIT 1");
                using var reader = await db.Execute(cmd);
                _studentIdColumnExists = await reader.ReadAsync();
                _studentIdColumnChecked = true;
            }
            catch
            {
                _studentIdColumnExists = false;
                _studentIdColumnChecked = true;
            }
            finally
            {
                SchemaLock.Release();
            }
        }

        public async Task<SchoolNotificationsPageRes> GetNotificationsPage(SchoolNotificationsPageReq req)
        {
            var orgId = ResolveOrgId(req.organizationid);
            var audience = NormalizeReaderAudience(req.audience);
            var canManage = audience == "admin" || audience == "staff";
            var callerEmail = FirstNonBlank(req.email, CurrentActor());

            Term? term = null;
            var weekly = new List<SchoolCalendarWeeklyRule>();
            var overrides = new List<SchoolCalendarDayOverride>();
            var assignedClasses = new List<SchoolNoticeClassOption>();
            DateTime today;

            using (var db = await dbprovider.GetDb())
            {
                await db.Connect();
                today = await GetOrgLocalTodayAsync(db, orgId);
                if (audience == "staff")
                {
                    assignedClasses = await LoadAssignedClassesForActorAsync(db, orgId, callerEmail);
                }
            }

            var terms = await termService.Select(new TermSelectReq { organizationid = orgId, status = "active" });
            var activeTerms = terms
                .Where(t => t.isactive && string.Equals(t.status, "active", StringComparison.OrdinalIgnoreCase))
                .ToList();
            term = activeTerms.FirstOrDefault(t => t.startdate.Date <= today && t.enddate.Date >= today)
                ?? activeTerms.OrderByDescending(t => t.startdate).FirstOrDefault();

            if (term != null)
            {
                var cal = await schoolCalendarService.GetPage(new SchoolCalendarPageReq
                {
                    termid = term.id,
                    organizationid = orgId,
                });
                term = cal.term;
                weekly = cal.weeklyrules;
                overrides = cal.dayoverrides;
            }

            var notices = await Select(new SchoolNoticeSelectReq
            {
                organizationid = orgId,
                audience = audience,
                studentid = req.studentid?.Trim() ?? "",
                email = callerEmail,
                actoremail = callerEmail,
                staffclassids = assignedClasses.Select(c => c.id).ToHashSet(StringComparer.OrdinalIgnoreCase),
                includemanagement = audience == "admin",
            });

            return new SchoolNotificationsPageRes
            {
                term = term,
                weeklyrules = weekly,
                dayoverrides = overrides,
                notices = notices,
                canmanage = canManage,
                assignedclasses = assignedClasses,
            };
        }

        public async Task<List<SchoolNotice>> Select(SchoolNoticeSelectReq req)
        {
            var orgId = req.organizationid?.Trim() ?? "";
            if (cache != null && !string.IsNullOrWhiteSpace(orgId) && string.IsNullOrWhiteSpace(req.id))
            {
                var staffClasses = req.staffclassids == null
                    ? ""
                    : string.Join(",", req.staffclassids.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
                var suffix = string.Join("|",
                    req.audience ?? "",
                    req.studentid ?? "",
                    req.email ?? "",
                    req.actoremail ?? "",
                    req.academicyear ?? "",
                    req.includemanagement ? "1" : "0",
                    staffClasses);
                return await cache.GetOrCreateAsync(orgId, CampuszaCache.Notices, suffix, CampuszaCache.NoticesTtl, async () =>
                {
                    using IDb db = await dbprovider.GetDb();
                    await db.Connect();
                    return await SelectTransaction(db, req);
                });
            }

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                return await SelectTransaction(db, req);
            }
        }

        public async Task<List<SchoolNotice>> SelectTransaction(IDb db, SchoolNoticeSelectReq req)
        {
            await EnsureClassColumnsAsync(db);
            await EnsureStudentIdColumnCheckAsync(db);
            
            var result = new List<SchoolNotice>();
            var studentIdSelect = _studentIdColumnExists 
                ? "COALESCE(student_id, '') AS student_id" 
                : "'' AS student_id";
            
            var query = $@"
                SELECT
                    id, organization_id, academic_year, title, body, audience,
                    COALESCE(class_id, '') AS class_id, COALESCE(class_name, '') AS class_name,
                    {studentIdSelect},
                    publish_from, publish_to, is_active,
                    created_at, updated_at, created_by, updated_by
                FROM school_notices
            ";

            var qb = querybuilderprovider.GetQueryBuilder(query);
            if (!string.IsNullOrWhiteSpace(req.id))
                qb.AddParameter("id", "=", "id", req.id, DbTypes.Types.String);
            if (!string.IsNullOrWhiteSpace(req.organizationid))
                qb.AddParameter("organization_id", "=", "organization_id", req.organizationid, DbTypes.Types.String);
            AcademicYearScope.Apply(qb, "academic_year", req.academicyear, includeBlank: true);

            qb.AddParameter("is_active", "=", "is_active", true, DbTypes.Types.Boolean);
            qb.AddOrderBy(QueryBuilder.Order.DESC, "created_at");

            var today = await GetOrgLocalTodayAsync(db, req.organizationid);
            var readerAudience = NormalizeReaderAudience(req.audience);
            var includeManagement = req.includemanagement && readerAudience == "admin";
            var studentClassIds = readerAudience == "student"
                ? await LoadStudentClassIdsAsync(db, req.organizationid, req.studentid, req.email)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var staffClassIds = req.staffclassids ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var actor = FirstNonBlank(req.actoremail, req.email, CurrentActor());

            using var reader = await db.Execute(qb.GetCommand(db));
            while (await reader.ReadAsync())
            {
                var notice = MapRow(reader);
                if (includeManagement)
                {
                    if (!notice.isactive) continue;
                    result.Add(notice);
                    continue;
                }

                if (!IsPublishedOn(notice, today))
                    continue;

                if (readerAudience == "staff")
                {
                    var isOwnClassNotice = !string.IsNullOrWhiteSpace(notice.classid)
                        && (staffClassIds.Contains(notice.classid)
                            || (!string.IsNullOrWhiteSpace(actor) && string.Equals(notice.createdby, actor, StringComparison.OrdinalIgnoreCase)));
                    if (!isOwnClassNotice && !MatchesReaderAudience(notice.audience, readerAudience))
                        continue;
                    result.Add(notice);
                    continue;
                }

                if (!MatchesReaderAudience(notice.audience, readerAudience))
                    continue;

                if (readerAudience == "student" && !string.IsNullOrWhiteSpace(notice.classid))
                {
                    if (!studentClassIds.Contains(notice.classid))
                        continue;
                }

                // Filter by student_id for parent/student audience
                if ((readerAudience == "student" || readerAudience == "parent") && !string.IsNullOrWhiteSpace(notice.studentid))
                {
                    // This notice is targeted to a specific student; only show if it matches
                    if (string.IsNullOrWhiteSpace(req.studentid) || !string.Equals(notice.studentid, req.studentid, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                result.Add(notice);
            }

            return result;
        }

        public async Task<SchoolNotice> Save(SchoolNoticeSaveReq req)
        {
            var orgId = ResolveOrgId(req.organizationid);
            if (string.IsNullOrWhiteSpace(req.body?.Trim()) && string.IsNullOrWhiteSpace(req.title?.Trim()))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Title or message body is required.");

            var audience = NormalizeNoticeAudience(req.audience);
            DateTime? publishFrom = ParseOptionalDate(req.publishfrom);
            DateTime? publishTo = ParseOptionalDate(req.publishto);
            if (publishFrom.HasValue && publishTo.HasValue && publishFrom.Value.Date > publishTo.Value.Date)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Publish from date cannot be after publish to date.");

            var actor = FirstNonBlank(req.actoremail, req.email, CurrentActor());
            var id = string.IsNullOrWhiteSpace(req.id) ? Guid.NewGuid().ToString() : req.id.Trim();
            var classId = req.classid?.Trim() ?? "";
            var className = "";
            string academicYear;

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await EnsureClassColumnsAsync(db);
                academicYear = await ResolveAcademicYearAsync(db, orgId, req.academicyear);

                var isAdmin = await IsAdminActorAsync(db, orgId, actor);
                if (!isAdmin)
                {
                    if (string.IsNullOrWhiteSpace(classId))
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Pick one of your classes for this notice.");

                    var assigned = await LoadAssignedClassesForActorAsync(db, orgId, actor);
                    var match = assigned.FirstOrDefault(c => string.Equals(c.id, classId, StringComparison.OrdinalIgnoreCase));
                    if (match == null)
                        throw new AppException(AppException.ErrorCodes.BadRequest, "You can post notices only for classes assigned to you.");
                    classId = match.id;
                    className = match.name;
                    audience = "student";
                }
                else if (!string.IsNullOrWhiteSpace(classId))
                {
                    className = await LookupClassNameAsync(db, orgId, classId);
                    audience = "student";
                }

                if (audience == "parent" && !await SchoolNoticeSchema.ParentAudienceAllowedAsync(db))
                    throw new AppException(AppException.ErrorCodes.BadRequest,
                        "Guardian-only notices need a database update (20261211_widen_school_notices_audience_parent.sql). Choose 'Everyone' for now.");

                const string query = @"
                    INSERT INTO school_notices (
                        id, organization_id, academic_year, title, body, audience,
                        class_id, class_name,
                        publish_from, publish_to, is_active,
                        created_at, updated_at, created_by, updated_by
                    ) VALUES (
                        @id, @organization_id, @academic_year, @title, @body, @audience,
                        @class_id, @class_name,
                        @publish_from, @publish_to, @is_active,
                        @created_at, @updated_at, @created_by, @updated_by
                    )
                    ON CONFLICT (id) DO UPDATE SET
                        academic_year = EXCLUDED.academic_year,
                        title = EXCLUDED.title,
                        body = EXCLUDED.body,
                        audience = EXCLUDED.audience,
                        class_id = EXCLUDED.class_id,
                        class_name = EXCLUDED.class_name,
                        publish_from = EXCLUDED.publish_from,
                        publish_to = EXCLUDED.publish_to,
                        is_active = EXCLUDED.is_active,
                        updated_at = EXCLUDED.updated_at,
                        updated_by = EXCLUDED.updated_by
                ";
                var cmd = db.GetCommand(query);
                db.AddParameter(cmd, "id", DbTypes.Types.String).Value = id;
                db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
                db.AddParameter(cmd, "academic_year", DbTypes.Types.String).Value = academicYear;
                db.AddParameter(cmd, "title", DbTypes.Types.String).Value = req.title?.Trim() ?? "";
                db.AddParameter(cmd, "body", DbTypes.Types.String).Value = req.body?.Trim() ?? "";
                db.AddParameter(cmd, "audience", DbTypes.Types.String).Value = audience;
                db.AddParameter(cmd, "class_id", DbTypes.Types.String).Value = classId;
                db.AddParameter(cmd, "class_name", DbTypes.Types.String).Value = className;
                db.AddParameter(cmd, "publish_from", DbTypes.Types.Date).Value =
                    publishFrom.HasValue ? publishFrom.Value.Date : DBNull.Value;
                db.AddParameter(cmd, "publish_to", DbTypes.Types.Date).Value =
                    publishTo.HasValue ? publishTo.Value.Date : DBNull.Value;
                db.AddParameter(cmd, "is_active", DbTypes.Types.Boolean).Value = true;
                db.AddParameter(cmd, "created_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "created_by", DbTypes.Types.String).Value = actor;
                db.AddParameter(cmd, "updated_by", DbTypes.Types.String).Value = actor;
                await db.ExecuteNonQuery(cmd);
            }

            cache?.Invalidate(orgId, CampuszaCache.Notices);
            var saved = await Select(new SchoolNoticeSelectReq { id = id, organizationid = orgId, audience = "admin", includemanagement = true });
            return saved.FirstOrDefault() ?? new SchoolNotice { id = id, organizationid = orgId };
        }

        public async Task Delete(SchoolNoticeDeleteReq req)
        {
            var orgId = ResolveOrgId(req.organizationid);
            if (string.IsNullOrWhiteSpace(req.id))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Notice id is required.");
            var actor = FirstNonBlank(req.actoremail, req.email, CurrentActor());

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await EnsureClassColumnsAsync(db);
                var isAdmin = await IsAdminActorAsync(db, orgId, actor);
                if (!isAdmin)
                {
                    var checkCmd = db.GetCommand(@"
                        SELECT created_by, COALESCE(class_id, '') AS class_id
                        FROM school_notices
                        WHERE id = @id AND organization_id = @organization_id AND is_active = true
                        LIMIT 1");
                    db.AddParameter(checkCmd, "id", DbTypes.Types.String).Value = req.id;
                    db.AddParameter(checkCmd, "organization_id", DbTypes.Types.String).Value = orgId;
                    using var checkReader = await db.Execute(checkCmd);
                    if (!await checkReader.ReadAsync())
                        return;
                    var createdBy = checkReader["created_by"]?.ToString() ?? "";
                    var noticeClassId = checkReader["class_id"]?.ToString() ?? "";
                    if (string.IsNullOrWhiteSpace(noticeClassId)
                        || !string.Equals(createdBy, actor, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new AppException(AppException.ErrorCodes.BadRequest, "You can only delete class notices you posted.");
                    }
                }

                const string query = @"
                    UPDATE school_notices
                    SET is_active = false, updated_at = @updated_at, updated_by = @updated_by
                    WHERE id = @id AND organization_id = @organization_id
                ";
                var cmd = db.GetCommand(query);
                db.AddParameter(cmd, "id", DbTypes.Types.String).Value = req.id;
                db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
                db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "updated_by", DbTypes.Types.String).Value = actor;
                await db.ExecuteNonQuery(cmd);
            }

            cache?.Invalidate(orgId, CampuszaCache.Notices);
        }

        private static SchoolNotice MapRow(DbDataReader reader)
        {
            return new SchoolNotice
            {
                id = reader["id"]?.ToString() ?? "",
                organizationid = reader["organization_id"] == DBNull.Value ? "" : reader["organization_id"].ToString() ?? "",
                academicyear = reader["academic_year"] == DBNull.Value ? "" : reader["academic_year"].ToString() ?? "",
                title = reader["title"] == DBNull.Value ? "" : reader["title"].ToString() ?? "",
                body = reader["body"] == DBNull.Value ? "" : reader["body"].ToString() ?? "",
                audience = reader["audience"] == DBNull.Value ? "all" : reader["audience"].ToString() ?? "all",
                classid = reader["class_id"] == DBNull.Value ? "" : reader["class_id"].ToString() ?? "",
                classname = reader["class_name"] == DBNull.Value ? "" : reader["class_name"].ToString() ?? "",
                publishfrom = reader["publish_from"] == DBNull.Value ? null : Convert.ToDateTime(reader["publish_from"]),
                publishto = reader["publish_to"] == DBNull.Value ? null : Convert.ToDateTime(reader["publish_to"]),
                isactive = reader["is_active"] != DBNull.Value && Convert.ToBoolean(reader["is_active"]),
                createdat = reader["created_at"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["created_at"]),
                updatedat = reader["updated_at"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["updated_at"]),
                createdby = reader["created_by"] == DBNull.Value ? "" : reader["created_by"].ToString() ?? "",
                updatedby = reader["updated_by"] == DBNull.Value ? "" : reader["updated_by"].ToString() ?? "",
            };
        }

        private static async Task<DateTime> GetOrgLocalTodayAsync(IDb db, string? orgId)
        {
            if (string.IsNullOrWhiteSpace(orgId))
                return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ExamOrganizationTimeService.ResolveTimeZone("{}")).Date;
            var cmd = db.GetCommand("SELECT settings FROM organizations WHERE id = @id AND is_active = true LIMIT 1");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = orgId;
            string settingsJson = "{}";
            using (var reader = await db.Execute(cmd))
            {
                if (await reader.ReadAsync() && reader["settings"] != DBNull.Value)
                    settingsJson = reader["settings"]?.ToString() ?? "{}";
            }
            var tz = ExamOrganizationTimeService.ResolveTimeZone(settingsJson);
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).Date;
        }

        private static async Task<string> ResolveAcademicYearAsync(IDb db, string orgId, string? requested)
        {
            if (!string.IsNullOrWhiteSpace(requested))
                return requested.Trim();
            var cmd = db.GetCommand(@"
                SELECT id::text FROM reference_values
                WHERE organization_id = @organization_id AND category = 'academic_year' AND is_active = true
                ORDER BY display_order ASC, name DESC LIMIT 1");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            using var reader = await db.Execute(cmd);
            if (await reader.ReadAsync() && reader[0] != DBNull.Value)
            {
                var found = reader[0]?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(found))
                    return found;
            }
            return AcademicYearScope.Require(requested);
        }

        private static async Task<bool> IsAdminActorAsync(IDb db, string orgId, string actorEmail)
        {
            if (string.IsNullOrWhiteSpace(actorEmail))
                return true;
            var cmd = db.GetCommand(@"
                SELECT role FROM users
                WHERE organization_id = @organization_id AND lower(email) = lower(@email) AND is_active = true
                LIMIT 1");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = actorEmail.Trim();
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                return false;
            return ExamMarkAccess.IsAdminRole(reader["role"]?.ToString() ?? "");
        }

        private static async Task<List<SchoolNoticeClassOption>> LoadAssignedClassesForActorAsync(IDb db, string orgId, string actorEmail)
        {
            var classes = new List<SchoolNoticeClassOption>();
            if (string.IsNullOrWhiteSpace(actorEmail))
                return classes;

            string staffId = "";
            var staffCmd = db.GetCommand(@"
                SELECT COALESCE(NULLIF(u.profile_id, ''), COALESCE(s.id, '')) AS staff_id
                FROM users u
                LEFT JOIN staff s ON s.organization_id = u.organization_id
                    AND s.is_active = true
                    AND lower(s.email) = lower(u.email)
                WHERE u.organization_id = @organization_id
                  AND lower(u.email) = lower(@email)
                  AND u.is_active = true
                LIMIT 1");
            db.AddParameter(staffCmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(staffCmd, "email", DbTypes.Types.String).Value = actorEmail.Trim();
            using (var r = await db.Execute(staffCmd))
            {
                if (await r.ReadAsync())
                    staffId = r["staff_id"]?.ToString()?.Trim() ?? "";
            }
            if (string.IsNullOrWhiteSpace(staffId))
                return classes;

            var clsCmd = db.GetCommand(@"
                SELECT DISTINCT c.id, c.name
                FROM classes c
                WHERE c.organization_id = @organization_id
                  AND c.is_active = true
                  AND (
                    c.class_teacher_id = @staff_id
                    OR c.assistant_mentor_id = @staff_id
                    OR EXISTS (
                        SELECT 1 FROM staff_schedules ss
                        WHERE ss.organization_id = c.organization_id
                          AND ss.class_id = c.id
                          AND ss.staff_id = @staff_id
                          AND ss.is_active = true
                    )
                  )
                ORDER BY c.name");
            db.AddParameter(clsCmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(clsCmd, "staff_id", DbTypes.Types.String).Value = staffId;
            using var reader = await db.Execute(clsCmd);
            while (await reader.ReadAsync())
            {
                var id = reader["id"]?.ToString()?.Trim() ?? "";
                var name = reader["name"]?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(id))
                    classes.Add(new SchoolNoticeClassOption { id = id, name = name });
            }
            return classes;
        }

        private static async Task<string> LookupClassNameAsync(IDb db, string orgId, string classId)
        {
            var cmd = db.GetCommand("SELECT name FROM classes WHERE id = @id AND organization_id = @organization_id LIMIT 1");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = classId;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            using var reader = await db.Execute(cmd);
            if (await reader.ReadAsync())
                return reader["name"]?.ToString()?.Trim() ?? "";
            return "";
        }

        private static async Task<HashSet<string>> LoadStudentClassIdsAsync(IDb db, string orgId, string? studentId, string? email)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var targetStudentId = (studentId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(targetStudentId) && !string.IsNullOrWhiteSpace(email))
            {
                var userCmd = db.GetCommand(@"
                    SELECT profile_id FROM users
                    WHERE organization_id = @organization_id
                      AND lower(email) = lower(@email)
                      AND is_active = true
                    LIMIT 1");
                db.AddParameter(userCmd, "organization_id", DbTypes.Types.String).Value = orgId;
                db.AddParameter(userCmd, "email", DbTypes.Types.String).Value = email.Trim();
                using var ur = await db.Execute(userCmd);
                if (await ur.ReadAsync())
                    targetStudentId = ur["profile_id"]?.ToString()?.Trim() ?? "";
            }
            if (string.IsNullOrWhiteSpace(targetStudentId))
                return ids;

            var cmd = db.GetCommand(@"
                SELECT class_id FROM student_enrollments
                WHERE organization_id = @organization_id
                  AND student_id = @student_id
                  AND is_active = true
                  AND is_current = true");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(cmd, "student_id", DbTypes.Types.String).Value = targetStudentId;
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                var cid = reader["class_id"]?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(cid))
                    ids.Add(cid);
            }
            return ids;
        }

        private static string FirstNonBlank(params string?[] candidates)
        {
            foreach (var c in candidates)
            {
                if (!string.IsNullOrWhiteSpace(c))
                    return c.Trim();
            }
            return "";
        }

        private static bool IsPublishedOn(SchoolNotice notice, DateTime today)
        {
            if (!notice.isactive) return false;
            if (notice.publishfrom.HasValue && notice.publishfrom.Value.Date > today) return false;
            if (notice.publishto.HasValue && notice.publishto.Value.Date < today) return false;
            return true;
        }

        private static string NormalizeReaderAudience(string raw)
        {
            var a = (raw ?? "staff").Trim().ToLowerInvariant();
            if (a == "student") return "student";
            if (a is "parent" or "guardian" or "guardians" or "parents") return "parent";
            if (a == "admin" || a == "admin_staff") return "admin";
            return "staff";
        }

        private static string NormalizeNoticeAudience(string raw)
        {
            var a = (raw ?? "all").Trim().ToLowerInvariant();
            if (a == "staff" || a == "student") return a;
            if (a is "parent" or "guardian" or "guardians" or "parents") return "parent";
            return "all";
        }

        private static bool MatchesReaderAudience(string noticeAudience, string readerAudience)
        {
            var na = NormalizeNoticeAudience(noticeAudience);
            var ra = NormalizeReaderAudience(readerAudience);
            if (na == "all") return true;
            if (ra == "admin") return true;
            // Guardians see parent notices and shared "all"/student class notices for their child.
            if (ra == "parent")
                return na is "parent" or "all" or "student";
            // Students do not see parent-only fee reminders.
            if (ra == "student" && na == "parent") return false;
            return string.Equals(na, ra, StringComparison.OrdinalIgnoreCase);
        }

        private static DateTime? ParseOptionalDate(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            if (DateTime.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return d.Date;
            throw new AppException(AppException.ErrorCodes.BadRequest, "Invalid date format.");
        }

        private string ResolveOrgId(string fromReq)
        {
            if (!string.IsNullOrWhiteSpace(fromReq))
                return fromReq.Trim();
            if (requeststate.usercontext?.organisationid > 0)
                return requeststate.usercontext.organisationid.ToString(CultureInfo.InvariantCulture);
            throw new AppException(AppException.ErrorCodes.BadRequest, "Organization ID is required.");
        }

        private string CurrentActor()
        {
            var email = requeststate.usercontext?.useremail?.Trim();
            if (!string.IsNullOrWhiteSpace(email)) return email;
            return requeststate.usercontext?.userid.ToString(CultureInfo.InvariantCulture) ?? "";
        }
    }
}
