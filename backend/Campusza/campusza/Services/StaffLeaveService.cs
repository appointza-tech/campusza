using Campusza.Models.Campusza;
using Campusza.Models;
using Campusza.Utils;
using System.Data.Common;
using System.Globalization;

namespace Campusza.Services.Campusza
{
    public class StaffLeaveService
    {
        IDbProvider dbprovider;
        IQueryBuilderProvider querybuilderprovider;
        RequestState requeststate;
        StaffService staffService;
        SchoolNoticeService schoolNoticeService;
        CampuszaCache? cache;

        public StaffLeaveService(
            IDbProvider dbprovider,
            IQueryBuilderProvider querybuilderprovider,
            RequestState requeststate,
            StaffService staffService,
            SchoolNoticeService schoolNoticeService,
            CampuszaCache? cache = null)
        {
            this.dbprovider = dbprovider;
            this.querybuilderprovider = querybuilderprovider;
            this.requeststate = requeststate;
            this.staffService = staffService;
            this.schoolNoticeService = schoolNoticeService;
            this.cache = cache;
        }

        private void InvalidateTimetable(string? organizationId)
        {
            var orgId = (organizationId ?? "").Trim();
            cache?.Invalidate(orgId, CampuszaCache.Timetable);
        }

        public async Task<List<StaffLeave>> Select(StaffLeaveSelectReq req)
        {
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                return await SelectTransaction(db, req);
            }
        }

        public async Task<List<StaffLeave>> SelectTransaction(IDb db, StaffLeaveSelectReq req)
        {
            List<StaffLeave> result = new List<StaffLeave>();
            string query = @"
                SELECT
                    id, staff_id, staff_name, leave_type, start_date, end_date, reason, status,
                    applied_date, approved_by, approved_date, rejected_reason, total_days,
                    organization_id, is_active
                FROM staff_leaves
            ";

            var queryBuilder = querybuilderprovider.GetQueryBuilder(query);

            // Always scope to the caller's organisation when available.
            var orgId = ResolveOrgId(req.organizationid, required: false);
            if (!string.IsNullOrWhiteSpace(orgId))
                req.organizationid = orgId;

            if (!string.IsNullOrWhiteSpace(req.id))
                queryBuilder.AddParameter("id", "=", "id", req.id, DbTypes.Types.String);
            if (!string.IsNullOrWhiteSpace(req.staffid))
                queryBuilder.AddParameter("staff_id", "=", "staff_id", req.staffid, DbTypes.Types.String);
            if (!string.IsNullOrWhiteSpace(req.status))
                queryBuilder.AddParameter("status", "=", "status", req.status, DbTypes.Types.String);
            if (!string.IsNullOrWhiteSpace(req.organizationid))
                queryBuilder.AddParameter("organization_id", "=", "organization_id", req.organizationid, DbTypes.Types.String);
            AcademicYearScope.Apply(queryBuilder, "academic_year", req.academicyear, includeBlank: true);

            queryBuilder.AddParameter("is_active", "=", "is_active", true, DbTypes.Types.Boolean);
            queryBuilder.AddOrderBy(QueryBuilder.Order.DESC, "applied_date");

            var command = queryBuilder.GetCommand(db);
            using (DbDataReader reader = await db.Execute(command))
            {
                while (await reader.ReadAsync())
                {
                    StaffLeave temp = new StaffLeave();
                    temp.id = reader["id"]?.ToString() ?? "";
                    temp.staffid = reader["staff_id"] == DBNull.Value ? "" : reader["staff_id"].ToString();
                    temp.staffname = reader["staff_name"] == DBNull.Value ? "" : reader["staff_name"].ToString();
                    temp.leavetype = reader["leave_type"] == DBNull.Value ? "" : reader["leave_type"].ToString();
                    temp.startdate = reader["start_date"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["start_date"]);
                    temp.enddate = reader["end_date"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["end_date"]);
                    temp.reason = reader["reason"] == DBNull.Value ? "" : reader["reason"].ToString();
                    temp.status = reader["status"] == DBNull.Value ? "" : reader["status"].ToString();
                    temp.applieddate = reader["applied_date"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["applied_date"]);
                    temp.approvedby = reader["approved_by"] == DBNull.Value ? "" : reader["approved_by"].ToString();
                    temp.approveddate = reader["approved_date"] == DBNull.Value ? null : Convert.ToDateTime(reader["approved_date"]);
                    temp.rejectedreason = reader["rejected_reason"] == DBNull.Value ? "" : reader["rejected_reason"].ToString();
                    temp.totaldays = reader["total_days"] == DBNull.Value ? 0 : Convert.ToInt32(reader["total_days"]);
                    temp.organizationid = reader["organization_id"] == DBNull.Value ? "" : reader["organization_id"].ToString();
                    temp.isactive = reader["is_active"] != DBNull.Value && Convert.ToBoolean(reader["is_active"]);
                    result.Add(temp);
                }
            }

            return result;
        }

        public async Task<StaffLeave> Insert(StaffLeave leave)
        {
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                await InsertTransaction(db, leave);
            }
            InvalidateTimetable(leave.organizationid);
            return leave;
        }

        public async Task InsertTransaction(IDb db, StaffLeave leave)
        {
            leave.organizationid = ResolveOrgId(leave.organizationid, required: true);
            leave.academicyear = await ResolveAcademicYearAsync(db, leave.organizationid, leave.academicyear);

            if (string.IsNullOrWhiteSpace(leave.leavetype))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Pick a leave type.");
            if (string.IsNullOrWhiteSpace(leave.reason))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter a reason for your leave.");

            await EnforceLeaveWriteRulesAsync(db, leave, isCreate: true);
            if (string.IsNullOrWhiteSpace(leave.staffid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose the staff member for this leave.");
            if (string.IsNullOrWhiteSpace(leave.staffname))
                leave.staffname = await LookupStaffNameAsync(db, leave.organizationid, leave.staffid);

            await EnsureNoOverlappingLeaveAsync(db, leave);

            leave.id = string.IsNullOrWhiteSpace(leave.id) ? Guid.NewGuid().ToString() : leave.id;
            leave.status = string.IsNullOrWhiteSpace(leave.status) ? "pending" : leave.status;
            leave.applieddate = !leave.applieddate.HasValue || leave.applieddate.Value == default
                ? DateTime.UtcNow.Date
                : leave.applieddate.Value.Date;
            leave.totaldays = leave.totaldays > 0
                ? leave.totaldays
                : Math.Max(1, (leave.enddate.Date - leave.startdate.Date).Days + 1);
            leave.isactive = true;

            string query = @"
                INSERT INTO staff_leaves (
                    id, staff_id, staff_name, leave_type, start_date, end_date, reason, status,
                    applied_date, approved_by, approved_date, rejected_reason, total_days,
                    organization_id, academic_year, is_active
                )
                VALUES (
                    @id, @staff_id, @staff_name, @leave_type, @start_date, @end_date, @reason, @status,
                    @applied_date, @approved_by, @approved_date, @rejected_reason, @total_days,
                    @organization_id, @academic_year, @is_active
                );
            ";

            DbCommand command = db.GetCommand(query);
            db.AddParameter(command, "id", DbTypes.Types.String).Value = leave.id;
            db.AddParameter(command, "staff_id", DbTypes.Types.String).Value = leave.staffid ?? "";
            db.AddParameter(command, "staff_name", DbTypes.Types.String).Value = leave.staffname ?? "";
            db.AddParameter(command, "leave_type", DbTypes.Types.String).Value = leave.leavetype ?? "";
            db.AddParameter(command, "start_date", DbTypes.Types.Date).Value = leave.startdate.Date;
            db.AddParameter(command, "end_date", DbTypes.Types.Date).Value = leave.enddate.Date;
            db.AddParameter(command, "reason", DbTypes.Types.String).Value = leave.reason ?? "";
            db.AddParameter(command, "status", DbTypes.Types.String).Value = leave.status ?? "pending";
            db.AddParameter(command, "applied_date", DbTypes.Types.Date).Value = (leave.applieddate ?? DateTime.UtcNow.Date).Date;
            db.AddParameter(command, "approved_by", DbTypes.Types.String).Value = leave.approvedby ?? "";
            db.AddParameter(command, "approved_date", DbTypes.Types.Date).Value = leave.approveddate == null ? DBNull.Value : leave.approveddate.Value.Date;
            db.AddParameter(command, "rejected_reason", DbTypes.Types.String).Value = leave.rejectedreason ?? "";
            db.AddParameter(command, "total_days", DbTypes.Types.Integer).Value = leave.totaldays;
            db.AddParameter(command, "organization_id", DbTypes.Types.String).Value = leave.organizationid ?? "";
            db.AddParameter(command, "academic_year", DbTypes.Types.String).Value = leave.academicyear ?? "";
            db.AddParameter(command, "is_active", DbTypes.Types.Boolean).Value = leave.isactive;

            await db.ExecuteNonQuery(command);
        }

        public async Task<StaffLeave> Update(StaffLeave leave)
        {
            StaffLeave? previous = null;
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                leave.organizationid = ResolveOrgId(leave.organizationid, required: true);
                if (!string.IsNullOrWhiteSpace(leave.id))
                {
                    previous = (await SelectTransaction(db, new StaffLeaveSelectReq
                    {
                        id = leave.id,
                        organizationid = leave.organizationid,
                    })).FirstOrDefault();
                }
                await UpdateTransaction(db, leave);
            }

            InvalidateTimetable(leave.organizationid);
            await TryNotifyLeaveDecisionAsync(previous, leave);
            return leave;
        }

        public async Task<bool> UpdateTransaction(IDb db, StaffLeave leave)
        {
            if (string.IsNullOrWhiteSpace(leave.id))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Leave id is required.");
            leave.organizationid = ResolveOrgId(leave.organizationid, required: true);

            await EnforceLeaveWriteRulesAsync(db, leave, isCreate: false);

            await EnsureNoOverlappingLeaveAsync(db, leave, leave.id);

            if (string.Equals(leave.status, DashboardRules.StaffLeaveApprovedStatus, StringComparison.OrdinalIgnoreCase)
                && leave.approveddate == null)
                leave.approveddate = DateTime.UtcNow.Date;
            var effectiveAppliedDate = !leave.applieddate.HasValue || leave.applieddate.Value == default
                ? DateTime.UtcNow.Date
                : leave.applieddate.Value.Date;

            string query = @"
                UPDATE staff_leaves
                SET
                    staff_id = @staff_id,
                    staff_name = @staff_name,
                    leave_type = @leave_type,
                    start_date = @start_date,
                    end_date = @end_date,
                    reason = @reason,
                    status = @status,
                    applied_date = @applied_date,
                    approved_by = @approved_by,
                    approved_date = @approved_date,
                    rejected_reason = @rejected_reason,
                    total_days = @total_days,
                    organization_id = @organization_id
                WHERE id = @id AND is_active = true
            ";

            DbCommand command = db.GetCommand(query);
            db.AddParameter(command, "id", DbTypes.Types.String).Value = leave.id ?? "";
            db.AddParameter(command, "staff_id", DbTypes.Types.String).Value = leave.staffid ?? "";
            db.AddParameter(command, "staff_name", DbTypes.Types.String).Value = leave.staffname ?? "";
            db.AddParameter(command, "leave_type", DbTypes.Types.String).Value = leave.leavetype ?? "";
            db.AddParameter(command, "start_date", DbTypes.Types.Date).Value = leave.startdate.Date;
            db.AddParameter(command, "end_date", DbTypes.Types.Date).Value = leave.enddate.Date;
            db.AddParameter(command, "reason", DbTypes.Types.String).Value = leave.reason ?? "";
            db.AddParameter(command, "status", DbTypes.Types.String).Value = leave.status ?? "";
            db.AddParameter(command, "applied_date", DbTypes.Types.Date).Value = effectiveAppliedDate;
            db.AddParameter(command, "approved_by", DbTypes.Types.String).Value = leave.approvedby ?? "";
            db.AddParameter(command, "approved_date", DbTypes.Types.Date).Value = leave.approveddate == null ? DBNull.Value : leave.approveddate.Value.Date;
            db.AddParameter(command, "rejected_reason", DbTypes.Types.String).Value = leave.rejectedreason ?? "";
            db.AddParameter(command, "total_days", DbTypes.Types.Integer).Value = leave.totaldays;
            db.AddParameter(command, "organization_id", DbTypes.Types.String).Value = leave.organizationid ?? "";

            return await db.ExecuteNonQuery(command) > 0;
        }

        public async Task<bool> Delete(StaffLeaveDeleteReq req)
        {
            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();
                var deleted = await DeleteTransaction(db, req);
                if (deleted)
                    InvalidateTimetable(req.organizationid);
                return deleted;
            }
        }

        public async Task<bool> DeleteTransaction(IDb db, StaffLeaveDeleteReq req)
        {
            if (string.IsNullOrWhiteSpace(req.id))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Leave id is required.");

            string query = @"
                UPDATE staff_leaves
                SET is_active = false
                WHERE id = @id AND is_active = true
            ";

            var command = db.GetCommand(query);
            db.AddParameter(command, "id", DbTypes.Types.String).Value = req.id ?? "";

            return await db.ExecuteNonQuery(command) > 0;
        }

        private async Task EnforceLeaveWriteRulesAsync(IDb db, StaffLeave leave, bool isCreate)
        {
            var orgId = leave.organizationid ?? "";
            var email = requeststate.usercontext?.useremail?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(email))
                email = leave.email?.Trim() ?? "";
            var (isAdmin, staffId) = await ResolveLeaveActorAsync(db, orgId, email);

            if (isAdmin)
            {
                if (StaffLeaveDecisionRules.IsDecisionStatus(leave.status)
                    && !StaffLeaveDecisionRules.CanActorDecide(staffId, leave.staffid))
                {
                    throw new AppException(
                        AppException.ErrorCodes.BadRequest,
                        "You cannot approve or reject your own leave request.");
                }

                if (StaffLeaveDecisionRules.IsDecisionStatus(leave.status)
                    && string.IsNullOrWhiteSpace(leave.approvedby))
                {
                    leave.approvedby = !string.IsNullOrWhiteSpace(email) ? email : "Admin";
                }

                return;
            }

            if (string.IsNullOrWhiteSpace(staffId))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Staff profile is required to apply for leave.");

            // Non-admins may only create/edit their own pending applications — never decide.
            leave.staffid = staffId;
            leave.status = DashboardRules.StaffLeavePendingStatus;
            leave.approvedby = "";
            leave.approveddate = null;
            leave.rejectedreason = "";

            if (!isCreate && !string.IsNullOrWhiteSpace(leave.id))
            {
                var existing = (await SelectTransaction(db, new StaffLeaveSelectReq
                {
                    id = leave.id,
                    organizationid = orgId,
                })).FirstOrDefault();

                if (existing == null)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Leave request not found.");

                if (!string.Equals(existing.staffid, staffId, StringComparison.OrdinalIgnoreCase))
                    throw new AppException(AppException.ErrorCodes.BadRequest, "You can only manage your own leave requests.");

                if (!string.Equals(existing.status, DashboardRules.StaffLeavePendingStatus, StringComparison.OrdinalIgnoreCase))
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Only pending leave requests can be edited by staff.");
            }
        }

        private async Task TryNotifyLeaveDecisionAsync(StaffLeave? previous, StaffLeave leave)
        {
            if (leave == null || string.IsNullOrWhiteSpace(leave.id))
                return;
            if (!StaffLeaveDecisionRules.IsStatusTransitionToDecision(previous?.status, leave.status))
                return;

            try
            {
                var (title, body) = StaffLeaveDecisionRules.BuildDecisionNotice(leave, leave.status);
                await schoolNoticeService.Save(new SchoolNoticeSaveReq
                {
                    organizationid = leave.organizationid ?? "",
                    title = title,
                    body = body,
                    audience = "staff",
                });
            }
            catch
            {
                // Leave decision must succeed even if notice delivery fails.
            }
        }

        private async Task<string> ResolveAcademicYearAsync(IDb db, string orgId, string? requested)
        {
            if (!string.IsNullOrWhiteSpace(requested))
                return requested.Trim();

            const string sql = @"
                SELECT id::text
                FROM reference_values
                WHERE organization_id = @organization_id
                  AND category = 'academic_year'
                  AND is_active = true
                ORDER BY display_order ASC, name DESC
                LIMIT 1";
            var cmd = db.GetCommand(sql);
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

        private string ResolveOrgId(string? fromReq, bool required)
        {
            if (!string.IsNullOrWhiteSpace(fromReq))
                return fromReq.Trim();
            if (requeststate.usercontext?.organisationid > 0)
                return requeststate.usercontext.organisationid.ToString(CultureInfo.InvariantCulture);
            if (required)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Organization ID is required.");
            return "";
        }

        private async Task<(bool isAdmin, string staffId)> ResolveLeaveActorAsync(IDb db, string orgId, string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return (false, "");

            const string sql = @"
                SELECT role, profile_id
                FROM users
                WHERE lower(email) = lower(@email)
                  AND organization_id = @organization_id
                  AND is_active = true
                LIMIT 1";

            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = email;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
            {
                var resolved = await staffService.ResolveStaffIdAsync(orgId, "", email);
                return (false, resolved ?? "");
            }

            var role = reader["role"]?.ToString() ?? "";
            var isAdmin = ExamMarkAccess.IsAdminRole(role);
            var staffId = reader["profile_id"] == DBNull.Value ? "" : reader["profile_id"].ToString() ?? "";
            if (string.IsNullOrWhiteSpace(staffId) && !isAdmin)
                staffId = await staffService.ResolveStaffIdAsync(orgId, "", email) ?? "";

            return (isAdmin, staffId);
        }

        private async Task<string> LookupStaffNameAsync(IDb db, string orgId, string staffId)
        {
            var cmd = db.GetCommand(@"
                SELECT COALESCE(NULLIF(full_name, ''), TRIM(COALESCE(first_name, '') || ' ' || COALESCE(last_name, '')))
                FROM staff
                WHERE organization_id = @organization_id
                  AND is_active = true
                  AND (id = @staff_id OR staff_id = @staff_id)
                LIMIT 1");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = orgId ?? "";
            db.AddParameter(cmd, "staff_id", DbTypes.Types.String).Value = staffId ?? "";
            using var reader = await db.Execute(cmd);
            if (await reader.ReadAsync() && reader[0] != DBNull.Value)
                return reader[0]?.ToString()?.Trim() ?? "";
            return "";
        }

        private static bool DateRangesOverlap(DateTime startA, DateTime endA, DateTime startB, DateTime endB)
        {
            return startA.Date <= endB.Date && endA.Date >= startB.Date;
        }

        private async Task EnsureNoOverlappingLeaveAsync(IDb db, StaffLeave leave, string? excludeLeaveId = null)
        {
            if (leave.startdate == default || leave.enddate == default)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Valid start and end dates are required.");
            if (leave.enddate.Date < leave.startdate.Date)
                throw new AppException(AppException.ErrorCodes.BadRequest, "End date must be on or after start date.");

            var existing = await SelectTransaction(db, new StaffLeaveSelectReq
            {
                organizationid = leave.organizationid ?? "",
                staffid = leave.staffid ?? "",
            });

            foreach (var other in existing)
            {
                if (!string.IsNullOrWhiteSpace(excludeLeaveId) &&
                    string.Equals(other.id, excludeLeaveId, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!other.isactive)
                    continue;
                if (string.Equals(other.status, "rejected", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (other.startdate == default || other.enddate == default)
                    continue;
                if (DateRangesOverlap(leave.startdate.Date, leave.enddate.Date, other.startdate.Date, other.enddate.Date))
                    throw new AppException(
                        AppException.ErrorCodes.BadRequest,
                        "This staff member already has leave for one or more of these dates.");
            }
        }
    }
}
