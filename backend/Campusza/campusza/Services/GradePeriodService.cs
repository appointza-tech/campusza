using Campusza.Models.Campusza;
using Campusza.Models;
using Campusza.Utils;
using System.Data.Common;
using System.Globalization;

namespace Campusza.Services.Campusza
{
    public class GradePeriodService
    {
        private readonly IDbProvider dbprovider;
        private readonly IQueryBuilderProvider querybuilderprovider;
        private readonly RequestState requeststate;
        private readonly OrganizationIdResolver organizationIdResolver;
        private readonly CampuszaCache? cache;

        public GradePeriodService(
            IDbProvider dbprovider,
            IQueryBuilderProvider querybuilderprovider,
            RequestState requeststate,
            OrganizationIdResolver organizationIdResolver,
            CampuszaCache? cache = null)
        {
            this.dbprovider = dbprovider;
            this.querybuilderprovider = querybuilderprovider;
            this.requeststate = requeststate;
            this.organizationIdResolver = organizationIdResolver;
            this.cache = cache;
        }

        public async Task<List<GradePeriod>> Select(GradePeriodSelectReq req)
        {
            var orgId = await organizationIdResolver.ResolveAsync(req.organizationid, req.email);
            if (string.IsNullOrWhiteSpace(orgId) && requeststate.usercontext?.organisationid > 0)
                orgId = requeststate.usercontext.organisationid.ToString(CultureInfo.InvariantCulture);
            req.organizationid = orgId ?? "";

            if (cache != null && !string.IsNullOrWhiteSpace(req.organizationid) && string.IsNullOrWhiteSpace(req.id))
            {
                var suffix = string.Join("|", req.gradeid ?? "", req.academicyearid ?? "", req.termid ?? "");
                return await cache.GetOrCreateAsync(req.organizationid, CampuszaCache.Timetable, "period:" + suffix, CampuszaCache.TimetableTtl, async () =>
                {
                    using IDb cachedDb = await dbprovider.GetDb();
                    await cachedDb.Connect();
                    return await SelectTransaction(cachedDb, req);
                });
            }

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            return await SelectTransaction(db, req);
        }

        private void InvalidateTimetable(string? organizationId)
        {
            var orgId = (organizationId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(orgId) && requeststate.usercontext?.organisationid > 0)
                orgId = requeststate.usercontext.organisationid.ToString();
            cache?.Invalidate(orgId, CampuszaCache.Timetable);
        }

        public async Task<List<GradePeriod>> SelectTransaction(IDb db, GradePeriodSelectReq req)
        {
            var result = new List<GradePeriod>();
            string query = @"
                SELECT id, organization_id, grade_id, grade_name,
                       academic_year_id, academic_year_name, term_id, term_name,
                       period_code, period_name, start_time, end_time, display_order, is_active,
                       created_at, updated_at, created_by, updated_by
                FROM grade_periods
            ";

            var queryBuilder = querybuilderprovider.GetQueryBuilder(query);

            if (!string.IsNullOrWhiteSpace(req.id))
                queryBuilder.AddParameter("id", "=", "id", req.id, DbTypes.Types.String);

            if (!string.IsNullOrWhiteSpace(req.organizationid))
                queryBuilder.AddParameter("organization_id", "=", "organization_id", req.organizationid, DbTypes.Types.String);

            if (!string.IsNullOrWhiteSpace(req.gradeid))
                queryBuilder.AddParameter("grade_id", "=", "grade_id", req.gradeid, DbTypes.Types.String);

            AcademicYearScope.Apply(queryBuilder, "academic_year_id", req.academicyearid);

            if (!string.IsNullOrWhiteSpace(req.termid))
                queryBuilder.AddParameter("term_id", "=", "term_id", req.termid, DbTypes.Types.String);

            queryBuilder.AddParameter("is_active", "=", "is_active", true, DbTypes.Types.Boolean);
            queryBuilder.AddOrderBy(QueryBuilder.Order.ASC, "display_order");

            var command = queryBuilder.GetCommand(db);
            using (DbDataReader reader = await db.Execute(command))
            {
                while (await reader.ReadAsync())
                    result.Add(MapRow(reader));
            }
            return result;
        }

        public async Task<GradePeriod> Insert(GradePeriod item)
        {
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await InsertTransaction(db, item);
            return item;
        }

        public async Task InsertTransaction(IDb db, GradePeriod item)
        {
            await EnsureOrganizationAsync(item);
            Validate(item);

            item.id = string.IsNullOrWhiteSpace(item.id) ? Guid.NewGuid().ToString() : item.id;
            item.isactive = true;
            item.createdat = DateTime.UtcNow;
            item.updatedat = item.createdat;
            item.createdby = ResolveActor();
            item.updatedby = item.createdby;
            if (item.displayorder < 0) item.displayorder = 0;
            if (string.IsNullOrWhiteSpace(item.periodcode))
                item.periodcode = $"P{item.displayorder}";

            const string query = @"
                INSERT INTO grade_periods (
                    id, organization_id, grade_id, grade_name,
                    academic_year_id, academic_year_name, term_id, term_name,
                    period_code, period_name, start_time, end_time, display_order, is_active,
                    created_at, updated_at, created_by, updated_by
                ) VALUES (
                    @id, @organization_id, @grade_id, @grade_name,
                    @academic_year_id, @academic_year_name, @term_id, @term_name,
                    @period_code, @period_name, @start_time, @end_time, @display_order, @is_active,
                    @created_at, @updated_at, @created_by, @updated_by
                )
                ON CONFLICT (organization_id, academic_year_id, term_id, grade_id, period_code)
                DO UPDATE SET
                    grade_name = EXCLUDED.grade_name,
                    academic_year_name = EXCLUDED.academic_year_name,
                    term_name = EXCLUDED.term_name,
                    period_name = EXCLUDED.period_name,
                    start_time = EXCLUDED.start_time,
                    end_time = EXCLUDED.end_time,
                    display_order = EXCLUDED.display_order,
                    is_active = true,
                    updated_at = EXCLUDED.updated_at,
                    updated_by = EXCLUDED.updated_by
            ";

            DbCommand command = db.GetCommand(query);
            BindWrite(db, command, item);
            await db.ExecuteNonQuery(command);
        }

        public async Task<GradePeriod> Update(GradePeriod item)
        {
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await UpdateTransaction(db, item);
            return item;
        }

        public async Task UpdateTransaction(IDb db, GradePeriod item)
        {
            if (string.IsNullOrWhiteSpace(item.id))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Id is required.");
            await EnsureOrganizationAsync(item);
            Validate(item);

            item.updatedat = DateTime.UtcNow;
            item.updatedby = ResolveActor();

            const string query = @"
                UPDATE grade_periods SET
                    grade_id = @grade_id,
                    grade_name = @grade_name,
                    academic_year_id = @academic_year_id,
                    academic_year_name = @academic_year_name,
                    term_id = @term_id,
                    term_name = @term_name,
                    period_code = @period_code,
                    period_name = @period_name,
                    start_time = @start_time,
                    end_time = @end_time,
                    display_order = @display_order,
                    updated_at = @updated_at,
                    updated_by = @updated_by
                WHERE id = @id AND organization_id = @organization_id
            ";

            DbCommand command = db.GetCommand(query);
            db.AddParameter(command, "id", DbTypes.Types.String).Value = item.id;
            db.AddParameter(command, "organization_id", DbTypes.Types.String).Value = item.organizationid ?? "";
            db.AddParameter(command, "grade_id", DbTypes.Types.String).Value = item.gradeid ?? "";
            db.AddParameter(command, "grade_name", DbTypes.Types.String).Value = item.gradename ?? "";
            db.AddParameter(command, "academic_year_id", DbTypes.Types.String).Value = item.academicyearid ?? "";
            db.AddParameter(command, "academic_year_name", DbTypes.Types.String).Value = item.academicyearname ?? "";
            db.AddParameter(command, "term_id", DbTypes.Types.String).Value = item.termid ?? "";
            db.AddParameter(command, "term_name", DbTypes.Types.String).Value = item.termname ?? "";
            db.AddParameter(command, "period_code", DbTypes.Types.String).Value = item.periodcode ?? "";
            db.AddParameter(command, "period_name", DbTypes.Types.String).Value = item.periodname ?? "";
            db.AddParameter(command, "start_time", DbTypes.Types.Time).Value = item.starttime;
            db.AddParameter(command, "end_time", DbTypes.Types.Time).Value = item.endtime;
            db.AddParameter(command, "display_order", DbTypes.Types.Integer).Value = item.displayorder;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = item.updatedat;
            db.AddParameter(command, "updated_by", DbTypes.Types.String).Value = item.updatedby ?? "";

            await db.ExecuteNonQuery(command);
        }

        public async Task<GradePeriod> Save(GradePeriod item)
        {
            GradePeriod saved;
            if (!string.IsNullOrWhiteSpace(item.id))
                saved = await Update(item);
            else
                saved = await Insert(item);
            InvalidateTimetable(saved.organizationid);
            return saved;
        }

        public async Task<bool> Delete(GradePeriodDeleteReq req)
        {
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            if (string.IsNullOrWhiteSpace(req.id))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Id is required.");

            var orgId = await organizationIdResolver.ResolveAsync(req.organizationid, "");
            if (string.IsNullOrWhiteSpace(orgId) && requeststate.usercontext?.organisationid > 0)
                orgId = requeststate.usercontext.organisationid.ToString(CultureInfo.InvariantCulture);

            string query = @"
                UPDATE grade_periods
                SET is_active = false, updated_at = @updated_at, updated_by = @updated_by
                WHERE id = @id
            ";
            if (!string.IsNullOrWhiteSpace(orgId))
                query += " AND organization_id = @organization_id";

            DbCommand command = db.GetCommand(query);
            db.AddParameter(command, "id", DbTypes.Types.String).Value = req.id;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(command, "updated_by", DbTypes.Types.String).Value = ResolveActor();
            if (!string.IsNullOrWhiteSpace(orgId))
                db.AddParameter(command, "organization_id", DbTypes.Types.String).Value = orgId;

            var deleted = await db.ExecuteNonQuery(command) > 0;
            if (deleted)
                InvalidateTimetable(orgId);
            return deleted;
        }

        public async Task<List<GradePeriod>> ReplaceSchedule(GradePeriodReplaceReq req)
        {
            if (string.IsNullOrWhiteSpace(req.gradeid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Grade is required.");
            if (string.IsNullOrWhiteSpace(req.termid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Term is required.");
            if (string.IsNullOrWhiteSpace(req.academicyearid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Academic year is required.");
            if (req.periods == null || req.periods.Count == 0)
                throw new AppException(AppException.ErrorCodes.BadRequest, "At least one period is required.");

            var orgId = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            req.organizationid = orgId;

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            const string deleteQuery = @"
                UPDATE grade_periods
                SET is_active = false, updated_at = @updated_at, updated_by = @updated_by
                WHERE organization_id = @organization_id
                  AND grade_id = @grade_id
                  AND academic_year_id = @academic_year_id
                  AND term_id = @term_id
                  AND is_active = true";

            DbCommand deleteCommand = db.GetCommand(deleteQuery);
            db.AddParameter(deleteCommand, "organization_id", DbTypes.Types.String).Value = orgId;
            db.AddParameter(deleteCommand, "grade_id", DbTypes.Types.String).Value = req.gradeid;
            db.AddParameter(deleteCommand, "academic_year_id", DbTypes.Types.String).Value = req.academicyearid;
            db.AddParameter(deleteCommand, "term_id", DbTypes.Types.String).Value = req.termid;
            db.AddParameter(deleteCommand, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(deleteCommand, "updated_by", DbTypes.Types.String).Value = ResolveActor();
            await db.ExecuteNonQuery(deleteCommand);

            var created = new List<GradePeriod>();
            foreach (var slot in req.periods.OrderBy(p => p.displayorder))
            {
                var row = new GradePeriod
                {
                    organizationid = orgId,
                    gradeid = req.gradeid,
                    gradename = string.IsNullOrWhiteSpace(req.gradename) ? req.gradeid : req.gradename,
                    academicyearid = req.academicyearid,
                    academicyearname = req.academicyearname ?? "",
                    termid = req.termid,
                    termname = req.termname ?? "",
                    periodcode = slot.periodcode,
                    periodname = slot.periodname,
                    starttime = slot.starttime,
                    endtime = slot.endtime,
                    displayorder = slot.displayorder,
                };
                await InsertTransaction(db, row);
                created.Add(row);
            }
            InvalidateTimetable(orgId);
            return created;
        }

        public async Task<List<GradePeriod>> CopyToGrade(GradePeriodCopyReq req)
        {
            if (string.IsNullOrWhiteSpace(req.fromgradeid) || string.IsNullOrWhiteSpace(req.togradeid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "From and to grade are required.");
            if (req.fromgradeid == req.togradeid)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose a different target grade.");
            if (string.IsNullOrWhiteSpace(req.termid) || string.IsNullOrWhiteSpace(req.academicyearid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Academic year and term are required.");

            var orgId = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            req.organizationid = orgId;

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var source = await SelectTransaction(db, new GradePeriodSelectReq
            {
                organizationid = orgId,
                gradeid = req.fromgradeid,
                academicyearid = req.academicyearid,
                termid = req.termid,
            });
            if (source.Count == 0)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Source grade has no periods to copy for this year and term.");

            var created = new List<GradePeriod>();
            foreach (var s in source)
            {
                var row = new GradePeriod
                {
                    organizationid = s.organizationid,
                    gradeid = req.togradeid,
                    gradename = string.IsNullOrWhiteSpace(req.togradename) ? req.togradeid : req.togradename,
                    academicyearid = req.academicyearid,
                    academicyearname = req.academicyearname ?? s.academicyearname,
                    termid = req.termid,
                    termname = req.termname ?? s.termname,
                    periodcode = s.periodcode,
                    periodname = s.periodname,
                    starttime = s.starttime,
                    endtime = s.endtime,
                    displayorder = s.displayorder,
                };
                await InsertTransaction(db, row);
                created.Add(row);
            }
            InvalidateTimetable(orgId);
            return created;
        }

        private async Task EnsureOrganizationAsync(GradePeriod item)
        {
            if (!string.IsNullOrWhiteSpace(item.organizationid))
                return;
            if (requeststate.usercontext?.organisationid > 0)
            {
                item.organizationid = requeststate.usercontext.organisationid.ToString(CultureInfo.InvariantCulture);
                return;
            }
            var orgId = await organizationIdResolver.ResolveAsync("", "");
            if (string.IsNullOrWhiteSpace(orgId))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Organization ID is required.");
            item.organizationid = orgId;
        }

        private static void Validate(GradePeriod item)
        {
            if (string.IsNullOrWhiteSpace(item.gradeid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Grade is required.");
            if (string.IsNullOrWhiteSpace(item.termid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Term is required.");
            if (string.IsNullOrWhiteSpace(item.academicyearid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Academic year is required.");
            if (string.IsNullOrWhiteSpace(item.periodname))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Period name is required.");
            if (item.endtime <= item.starttime)
                throw new AppException(AppException.ErrorCodes.BadRequest, "End time must be after start time.");
        }

        private void BindWrite(IDb db, DbCommand command, GradePeriod item)
        {
            db.AddParameter(command, "id", DbTypes.Types.String).Value = item.id;
            db.AddParameter(command, "organization_id", DbTypes.Types.String).Value = item.organizationid ?? "";
            db.AddParameter(command, "grade_id", DbTypes.Types.String).Value = item.gradeid ?? "";
            db.AddParameter(command, "grade_name", DbTypes.Types.String).Value = item.gradename ?? "";
            db.AddParameter(command, "academic_year_id", DbTypes.Types.String).Value = item.academicyearid ?? "";
            db.AddParameter(command, "academic_year_name", DbTypes.Types.String).Value = item.academicyearname ?? "";
            db.AddParameter(command, "term_id", DbTypes.Types.String).Value = item.termid ?? "";
            db.AddParameter(command, "term_name", DbTypes.Types.String).Value = item.termname ?? "";
            db.AddParameter(command, "period_code", DbTypes.Types.String).Value = item.periodcode ?? "";
            db.AddParameter(command, "period_name", DbTypes.Types.String).Value = item.periodname ?? "";
            db.AddParameter(command, "start_time", DbTypes.Types.Time).Value = item.starttime;
            db.AddParameter(command, "end_time", DbTypes.Types.Time).Value = item.endtime;
            db.AddParameter(command, "display_order", DbTypes.Types.Integer).Value = item.displayorder;
            db.AddParameter(command, "is_active", DbTypes.Types.Boolean).Value = item.isactive;
            db.AddParameter(command, "created_at", DbTypes.Types.DateTime).Value = item.createdat;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = item.updatedat;
            db.AddParameter(command, "created_by", DbTypes.Types.String).Value = item.createdby ?? "";
            db.AddParameter(command, "updated_by", DbTypes.Types.String).Value = item.updatedby ?? "";
        }

        private static GradePeriod MapRow(DbDataReader reader)
        {
            return new GradePeriod
            {
                id = reader["id"]?.ToString() ?? "",
                organizationid = reader["organization_id"] == DBNull.Value ? "" : reader["organization_id"].ToString() ?? "",
                gradeid = reader["grade_id"] == DBNull.Value ? "" : reader["grade_id"].ToString() ?? "",
                gradename = reader["grade_name"] == DBNull.Value ? "" : reader["grade_name"].ToString() ?? "",
                academicyearid = ColumnString(reader, "academic_year_id"),
                academicyearname = ColumnString(reader, "academic_year_name"),
                termid = ColumnString(reader, "term_id"),
                termname = ColumnString(reader, "term_name"),
                periodcode = reader["period_code"] == DBNull.Value ? "" : reader["period_code"].ToString() ?? "",
                periodname = reader["period_name"] == DBNull.Value ? "" : reader["period_name"].ToString() ?? "",
                starttime = reader["start_time"] == DBNull.Value ? TimeSpan.Zero : (TimeSpan)reader["start_time"],
                endtime = reader["end_time"] == DBNull.Value ? TimeSpan.Zero : (TimeSpan)reader["end_time"],
                displayorder = reader["display_order"] == DBNull.Value ? 0 : Convert.ToInt32(reader["display_order"]),
                isactive = reader["is_active"] != DBNull.Value && Convert.ToBoolean(reader["is_active"]),
                createdat = reader["created_at"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["created_at"]),
                updatedat = reader["updated_at"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["updated_at"]),
                createdby = reader["created_by"] == DBNull.Value ? "" : reader["created_by"].ToString() ?? "",
                updatedby = reader["updated_by"] == DBNull.Value ? "" : reader["updated_by"].ToString() ?? "",
            };
        }

        private static string ColumnString(DbDataReader reader, string column)
        {
            try
            {
                var ordinal = reader.GetOrdinal(column);
                return reader.IsDBNull(ordinal) ? "" : reader.GetString(ordinal);
            }
            catch (IndexOutOfRangeException)
            {
                return "";
            }
        }

        private string ResolveActor()
        {
            var email = requeststate.usercontext?.useremail?.Trim();
            if (!string.IsNullOrWhiteSpace(email))
                return email;
            var id = requeststate.usercontext?.userid ?? -1;
            return id > 0 ? id.ToString() : "system";
        }
    }
}
