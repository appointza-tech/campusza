using System.Data.Common;
using System.Globalization;
using System.Net;
using Campusza.Models.Campusza;
using Campusza.Utils;
using ClosedXML.Excel;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;

namespace Campusza.Services.Campusza
{
    public class FeeInstalmentInput
    {
        public string duedate { get; set; } = "";
        public decimal amount { get; set; }
    }

    public class FeePlanReq
    {
        public string organizationid { get; set; } = "";
        public string email { get; set; } = "";
        public string academicyear { get; set; } = "";
        public string classid { get; set; } = "";
        public string feehead { get; set; } = "tuition";
        public string title { get; set; } = "";
        public decimal amount { get; set; }
        public string frequency { get; set; } = "yearly";
        public decimal latefee { get; set; }
        public List<FeeInstalmentInput> instalments { get; set; } = new();
    }

    public class FeeAssignReq
    {
        public string organizationid { get; set; } = "";
        public string email { get; set; } = "";
        public string planid { get; set; } = "";
    }

    public class FeeConcessionReq
    {
        public string organizationid { get; set; } = "";
        public string email { get; set; } = "";
        public string studentid { get; set; } = "";
        public string planid { get; set; } = "";
        public string kind { get; set; } = "other";
        public decimal amount { get; set; }
        public string reason { get; set; } = "";
    }

    public class FeePaymentReq
    {
        public string organizationid { get; set; } = "";
        public string email { get; set; } = "";
        public string studentfeeid { get; set; } = "";
        public decimal amount { get; set; }
        public string mode { get; set; } = "cash";
        public string paidon { get; set; } = "";
        public string reference { get; set; } = "";
    }

    public class FeePaymentSaved
    {
        public string receiptid { get; set; } = "";
        public string receiptnumber { get; set; } = "";
        public decimal amount { get; set; }
        public decimal balance { get; set; }
    }

    public class FeeReceiptReq
    {
        public string organizationid { get; set; } = "";
        public string email { get; set; } = "";
        public string receiptid { get; set; } = "";
        public string papersize { get; set; } = "A4";
        public string reason { get; set; } = "";
    }

    public class FeeDuesReq
    {
        public string organizationid { get; set; } = "";
        public string email { get; set; } = "";
        public string academicyear { get; set; } = "";
        public string classid { get; set; } = "";
        public string studentid { get; set; } = "";
        public string feehead { get; set; } = "";
        public string search { get; set; } = "";
        public int overduedays { get; set; }
        public string date { get; set; } = "";
    }

    public class FeeReceiptRow
    {
        public string receiptid { get; set; } = "";
        public string receiptnumber { get; set; } = "";
        public string studentid { get; set; } = "";
        public string studentname { get; set; } = "";
        public string classname { get; set; } = "";
        public string rollnumber { get; set; } = "";
        public string feeheads { get; set; } = "";
        public string paymentmode { get; set; } = "";
        public string paymentreference { get; set; } = "";
        public string paidon { get; set; } = "";
        public decimal amount { get; set; }
        public string status { get; set; } = "issued";
        public string cashier { get; set; } = "";
    }

    public class FeeDueRow
    {
        public string studentfeeid { get; set; } = "";
        public string studentid { get; set; } = "";
        public string studentname { get; set; } = "";
        public string classname { get; set; } = "";
        public string parentphone { get; set; } = "";
        public string feehead { get; set; } = "";
        public string title { get; set; } = "";
        public string duedate { get; set; } = "";
        public int overduedays { get; set; }
        public decimal balance { get; set; }
        /// <summary>overdue | due-today | upcoming | no-due-date</summary>
        public string duestatus { get; set; } = "";
    }

    public class FeeDayReport
    {
        public string date { get; set; } = "";
        public decimal total { get; set; }
        public List<FeeDayBucket> bymode { get; set; } = new();
        public List<FeeDayBucket> bycashier { get; set; } = new();
    }

    public class FeeDayBucket
    {
        public string label { get; set; } = "";
        public decimal amount { get; set; }
    }

    public class FeeStudentOption
    {
        public string id { get; set; } = "";
        public string name { get; set; } = "";
    }

    public class FeeBillingService
    {
        private static readonly HashSet<string> Heads = new(StringComparer.OrdinalIgnoreCase)
        {
            "tuition", "transport", "admission", "exam", "other",
        };
        private static readonly HashSet<string> Frequencies = new(StringComparer.OrdinalIgnoreCase)
        {
            "monthly", "quarterly", "term", "yearly",
        };
        private static readonly HashSet<string> Modes = new(StringComparer.OrdinalIgnoreCase)
        {
            "cash", "upi", "cheque", "bank_transfer", "card",
        };
        private static readonly HashSet<string> ConcessionKinds = new(StringComparer.OrdinalIgnoreCase)
        {
            "sibling", "staff_child", "scholarship", "other",
        };

        private readonly IDbProvider dbprovider;
        private readonly OrganizationIdResolver organizationIdResolver;
        private readonly ISchoolMessageProvider messages;
        private readonly CampuszaCache? cache;

        public FeeBillingService(IDbProvider dbprovider, OrganizationIdResolver organizationIdResolver, ISchoolMessageProvider messages, CampuszaCache? cache = null)
        {
            this.dbprovider = dbprovider;
            this.organizationIdResolver = organizationIdResolver;
            this.messages = messages;
            this.cache = cache;
        }

        public async Task<string> SavePlan(FeePlanReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            var year = AcademicYearScope.Require(req.academicyear);
            var head = (req.feehead ?? "").Trim().ToLowerInvariant();
            var frequency = (req.frequency ?? "").Trim().ToLowerInvariant();
            if (!Heads.Contains(head))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose a fee head: Tuition, Transport, Admission, Exam, or Other.");
            if (!Frequencies.Contains(frequency))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose monthly, quarterly, term, or yearly.");
            if (req.amount <= 0)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter an amount greater than zero.");
            if (string.IsNullOrWhiteSpace(req.classid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose a class.");

            var instalments = BuildInstalments(req);
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var className = await ClassLabel(db, org, req.classid);
            var planId = Guid.NewGuid().ToString();
            var now = DateTime.UtcNow;
            await db.BeginTransaction();
            try
            {
                var cmd = db.GetCommand(@"
                    INSERT INTO fee_plans (
                        id, organization_id, academic_year, class_id, class_name, fee_head, title,
                        amount, frequency, late_fee, is_active, created_at, updated_at, created_by, updated_by
                    ) VALUES (
                        @id, @organization_id, @academic_year, @class_id, @class_name, @fee_head, @title,
                        @amount, @frequency, @late_fee, true, @created_at, @updated_at, @actor, @actor
                    )");
                db.AddParameter(cmd, "id", DbTypes.Types.String).Value = planId;
                db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
                db.AddParameter(cmd, "academic_year", DbTypes.Types.String).Value = year;
                db.AddParameter(cmd, "class_id", DbTypes.Types.String).Value = req.classid;
                db.AddParameter(cmd, "class_name", DbTypes.Types.String).Value = className;
                db.AddParameter(cmd, "fee_head", DbTypes.Types.String).Value = head;
                db.AddParameter(cmd, "title", DbTypes.Types.String).Value = string.IsNullOrWhiteSpace(req.title) ? HeadLabel(head) : req.title.Trim();
                db.AddParameter(cmd, "amount", DbTypes.Types.Decimal).Value = req.amount;
                db.AddParameter(cmd, "frequency", DbTypes.Types.String).Value = frequency;
                db.AddParameter(cmd, "late_fee", DbTypes.Types.Decimal).Value = req.latefee < 0 ? 0 : req.latefee;
                db.AddParameter(cmd, "created_at", DbTypes.Types.DateTime).Value = now;
                db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = now;
                db.AddParameter(cmd, "actor", DbTypes.Types.String).Value = req.email ?? "";
                await db.ExecuteNonQuery(cmd);
                var sequence = 1;
                foreach (var instalment in instalments)
                {
                    var row = db.GetCommand(@"
                        INSERT INTO fee_plan_instalments (id, plan_id, organization_id, sequence_no, due_date, amount, is_active)
                        VALUES (@id, @plan_id, @organization_id, @sequence_no, @due_date, @amount, true)");
                    db.AddParameter(row, "id", DbTypes.Types.String).Value = Guid.NewGuid().ToString();
                    db.AddParameter(row, "plan_id", DbTypes.Types.String).Value = planId;
                    db.AddParameter(row, "organization_id", DbTypes.Types.String).Value = org;
                    db.AddParameter(row, "sequence_no", DbTypes.Types.Integer).Value = sequence++;
                    db.AddParameter(row, "due_date", DbTypes.Types.Date).Value = instalment.due;
                    db.AddParameter(row, "amount", DbTypes.Types.Decimal).Value = instalment.amount;
                    await db.ExecuteNonQuery(row);
                }
                await db.CommitTransaction();
                return planId;
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task<int> AssignPlan(FeeAssignReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var plan = await ReadPlan(db, org, req.planid);
            var instalments = await ReadInstalments(db, org, req.planid);
            var students = await ClassStudents(db, org, plan.ClassId, plan.Year);
            if (students.Count == 0)
                throw new AppException(AppException.ErrorCodes.BadRequest, "This class has no students for the selected year.");
            var created = 0;
            var now = DateTime.UtcNow;
            await db.BeginTransaction();
            try
            {
                foreach (var student in students)
                {
                    var concession = await ConcessionLeft(db, org, student.Id, req.planid);
                    foreach (var instalment in instalments)
                    {
                        if (await FeeExists(db, org, student.Id, req.planid, instalment.due))
                            continue;
                        var discount = Math.Min(concession, instalment.amount);
                        concession -= discount;
                        var total = instalment.amount - discount;
                        if (total < 0) total = 0;
                        var id = Guid.NewGuid().ToString();
                        var cmd = db.GetCommand(@"
                            INSERT INTO student_fees (
                                id, organization_id, student_id, student_name, enrollment_id, academic_year,
                                term_id, term_name, class_id, class_name, fee_type, title, currency,
                                total_amount, paid_amount, status, due_date, notes, source, source_batch_id,
                                class_fee_configuration_id, late_fee, fee_plan_id, is_active, created_at, updated_at, created_by, updated_by
                            ) VALUES (
                                @id, @organization_id, @student_id, @student_name, @enrollment_id, @academic_year,
                                @term_id, @term_name, @class_id, @class_name, @fee_type, @title, 'INR',
                                @total_amount, 0, @status, @due_date, @notes, 'class_bulk', '',
                                '', @late_fee, @fee_plan_id, true, @created_at, @updated_at, @actor, @actor
                            )");
                        db.AddParameter(cmd, "id", DbTypes.Types.String).Value = id;
                        db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
                        db.AddParameter(cmd, "student_id", DbTypes.Types.String).Value = student.Id;
                        db.AddParameter(cmd, "student_name", DbTypes.Types.String).Value = student.Name;
                        db.AddParameter(cmd, "enrollment_id", DbTypes.Types.String).Value = student.EnrollmentId;
                        db.AddParameter(cmd, "academic_year", DbTypes.Types.String).Value = plan.Year;
                        db.AddParameter(cmd, "term_id", DbTypes.Types.String).Value = student.TermId;
                        db.AddParameter(cmd, "term_name", DbTypes.Types.String).Value = student.TermName;
                        db.AddParameter(cmd, "class_id", DbTypes.Types.String).Value = plan.ClassId;
                        db.AddParameter(cmd, "class_name", DbTypes.Types.String).Value = plan.ClassName;
                        db.AddParameter(cmd, "fee_type", DbTypes.Types.String).Value = plan.Head;
                        db.AddParameter(cmd, "title", DbTypes.Types.String).Value = plan.Title;
                        db.AddParameter(cmd, "total_amount", DbTypes.Types.Decimal).Value = total;
                        db.AddParameter(cmd, "status", DbTypes.Types.String).Value = total == 0 ? "waived" : "unpaid";
                        db.AddParameter(cmd, "due_date", DbTypes.Types.Date).Value = instalment.due;
                        db.AddParameter(cmd, "notes", DbTypes.Types.String).Value = discount > 0 ? "Concession applied." : "";
                        db.AddParameter(cmd, "late_fee", DbTypes.Types.Decimal).Value = plan.LateFee;
                        db.AddParameter(cmd, "fee_plan_id", DbTypes.Types.String).Value = req.planid;
                        db.AddParameter(cmd, "created_at", DbTypes.Types.DateTime).Value = now;
                        db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = now;
                        db.AddParameter(cmd, "actor", DbTypes.Types.String).Value = req.email ?? "";
                        await db.ExecuteNonQuery(cmd);
                        created++;
                    }
                }
                await db.CommitTransaction();
                return created;
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task SaveConcession(FeeConcessionReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            var kind = (req.kind ?? "").Trim().ToLowerInvariant();
            if (!ConcessionKinds.Contains(kind))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose sibling, staff child, scholarship, or other.");
            if (req.amount <= 0)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter a concession amount.");
            if (string.IsNullOrWhiteSpace(req.reason))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Write a reason for the concession.");
            if (string.IsNullOrWhiteSpace(req.studentid))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose a student.");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var cmd = db.GetCommand(@"
                INSERT INTO fee_concessions (id, organization_id, student_id, plan_id, kind, amount, reason, is_active, created_at, created_by)
                VALUES (@id, @organization_id, @student_id, @plan_id, @kind, @amount, @reason, true, @created_at, @actor)");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = Guid.NewGuid().ToString();
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            db.AddParameter(cmd, "student_id", DbTypes.Types.String).Value = req.studentid.Trim();
            db.AddParameter(cmd, "plan_id", DbTypes.Types.String).Value = req.planid ?? "";
            db.AddParameter(cmd, "kind", DbTypes.Types.String).Value = kind;
            db.AddParameter(cmd, "amount", DbTypes.Types.Decimal).Value = req.amount;
            db.AddParameter(cmd, "reason", DbTypes.Types.String).Value = req.reason.Trim();
            db.AddParameter(cmd, "created_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "actor", DbTypes.Types.String).Value = req.email ?? "";
            await db.ExecuteNonQuery(cmd);
        }

        public async Task<FeePaymentSaved> RecordPayment(FeePaymentReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            var mode = (req.mode ?? "").Trim().ToLowerInvariant();
            if (!Modes.Contains(mode))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose cash, UPI, cheque, bank transfer, or card.");
            if (req.amount <= 0)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter the amount received.");
            if (!FeeDate.Unspecified(ParseDate(req.paidon)).HasValue)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter the payment date as 01-06-2026.");
            var paidOn = FeeDate.Unspecified(ParseDate(req.paidon))!.Value;

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await db.BeginTransaction();
            try
            {
                var fee = await ReadFee(db, org, req.studentfeeid);
                var balance = fee.Total + fee.LateFee - fee.Paid;
                if (req.amount > balance)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "This is more than the amount still due.");
                var school = await SchoolName(db, org);
                var number = await NextReceiptNumber(db, org);
                var receiptId = Guid.NewGuid().ToString();
                var words = InrWords.Format(req.amount);
                var insert = db.GetCommand(@"
                    INSERT INTO fee_receipts (
                        id, organization_id, receipt_number, student_id, student_name, class_name, roll_number,
                        parent_name, school_name, amount, amount_words, fee_heads, payment_mode, payment_reference,
                        paid_on, cashier, status, cancel_reason, created_at, created_by
                    ) VALUES (
                        @id, @organization_id, @receipt_number, @student_id, @student_name, @class_name, @roll_number,
                        @parent_name, @school_name, @amount, @amount_words, @fee_heads, @payment_mode, @payment_reference,
                        @paid_on, @cashier, 'issued', '', @created_at, @actor
                    )");
                db.AddParameter(insert, "id", DbTypes.Types.String).Value = receiptId;
                db.AddParameter(insert, "organization_id", DbTypes.Types.String).Value = org;
                db.AddParameter(insert, "receipt_number", DbTypes.Types.String).Value = number;
                db.AddParameter(insert, "student_id", DbTypes.Types.String).Value = fee.StudentId;
                db.AddParameter(insert, "student_name", DbTypes.Types.String).Value = fee.StudentName;
                db.AddParameter(insert, "class_name", DbTypes.Types.String).Value = fee.ClassName;
                db.AddParameter(insert, "roll_number", DbTypes.Types.String).Value = fee.Roll;
                db.AddParameter(insert, "parent_name", DbTypes.Types.String).Value = fee.ParentName;
                db.AddParameter(insert, "school_name", DbTypes.Types.String).Value = school;
                db.AddParameter(insert, "amount", DbTypes.Types.Decimal).Value = req.amount;
                db.AddParameter(insert, "amount_words", DbTypes.Types.String).Value = words;
                db.AddParameter(insert, "fee_heads", DbTypes.Types.String).Value = fee.Title;
                db.AddParameter(insert, "payment_mode", DbTypes.Types.String).Value = mode;
                db.AddParameter(insert, "payment_reference", DbTypes.Types.String).Value = req.reference ?? "";
                db.AddParameter(insert, "paid_on", DbTypes.Types.Date).Value = paidOn;
                var cashierName = await ResolvePersonNameAsync(db, org, req.email);
                db.AddParameter(insert, "cashier", DbTypes.Types.String).Value = cashierName;
                db.AddParameter(insert, "created_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(insert, "actor", DbTypes.Types.String).Value = req.email ?? "";
                await db.ExecuteNonQuery(insert);

                var pay = db.GetCommand(@"
                    INSERT INTO fee_payments (
                        id, organization_id, student_fee_id, receipt_id, amount, payment_mode, payment_reference, paid_on, cashier, created_at, created_by
                    ) VALUES (
                        @id, @organization_id, @student_fee_id, @receipt_id, @amount, @payment_mode, @payment_reference, @paid_on, @cashier, @created_at, @actor
                    )");
                db.AddParameter(pay, "id", DbTypes.Types.String).Value = Guid.NewGuid().ToString();
                db.AddParameter(pay, "organization_id", DbTypes.Types.String).Value = org;
                db.AddParameter(pay, "student_fee_id", DbTypes.Types.String).Value = fee.Id;
                db.AddParameter(pay, "receipt_id", DbTypes.Types.String).Value = receiptId;
                db.AddParameter(pay, "amount", DbTypes.Types.Decimal).Value = req.amount;
                db.AddParameter(pay, "payment_mode", DbTypes.Types.String).Value = mode;
                db.AddParameter(pay, "payment_reference", DbTypes.Types.String).Value = req.reference ?? "";
                db.AddParameter(pay, "paid_on", DbTypes.Types.Date).Value = paidOn;
                db.AddParameter(pay, "cashier", DbTypes.Types.String).Value = cashierName;
                db.AddParameter(pay, "created_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(pay, "actor", DbTypes.Types.String).Value = req.email ?? "";
                await db.ExecuteNonQuery(pay);

                var paid = fee.Paid + req.amount;
                var owed = fee.Total + fee.LateFee;
                var status = paid <= 0 ? "unpaid" : paid + 0.001m >= owed ? "paid" : "partial";
                if (status != "paid" && fee.Due.HasValue && fee.Due.Value.Date < DateTime.UtcNow.Date)
                    status = "overdue";
                var update = db.GetCommand(@"
                    UPDATE student_fees
                    SET paid_amount = @paid_amount, status = @status, updated_at = @updated_at, updated_by = @actor
                    WHERE id = @id AND organization_id = @organization_id");
                db.AddParameter(update, "paid_amount", DbTypes.Types.Decimal).Value = paid;
                db.AddParameter(update, "status", DbTypes.Types.String).Value = status;
                db.AddParameter(update, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(update, "actor", DbTypes.Types.String).Value = req.email ?? "";
                db.AddParameter(update, "id", DbTypes.Types.String).Value = fee.Id;
                db.AddParameter(update, "organization_id", DbTypes.Types.String).Value = org;
                await db.ExecuteNonQuery(update);
                await db.CommitTransaction();
                return new FeePaymentSaved
                {
                    receiptid = receiptId,
                    receiptnumber = number,
                    amount = req.amount,
                    balance = balance - req.amount,
                };
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task CancelReceipt(FeeReceiptReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            if (string.IsNullOrWhiteSpace(req.reason))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Write why this receipt is cancelled.");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await db.BeginTransaction();
            try
            {
                var cmd = db.GetCommand(@"
                    UPDATE fee_receipts
                    SET status = 'cancelled', cancel_reason = @reason, cancelled_at = @cancelled_at
                    WHERE id = @id AND organization_id = @organization_id AND status = 'issued'");
                db.AddParameter(cmd, "reason", DbTypes.Types.String).Value = req.reason.Trim();
                db.AddParameter(cmd, "cancelled_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                db.AddParameter(cmd, "id", DbTypes.Types.String).Value = req.receiptid;
                db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
                if (await db.ExecuteNonQuery(cmd) == 0)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "This receipt is already cancelled or was not found.");
                var pay = db.GetCommand("SELECT student_fee_id, amount FROM fee_payments WHERE receipt_id = @id AND organization_id = @organization_id");
                db.AddParameter(pay, "id", DbTypes.Types.String).Value = req.receiptid;
                db.AddParameter(pay, "organization_id", DbTypes.Types.String).Value = org;
                string feeId = "";
                decimal amount = 0;
                using (var reader = await db.Execute(pay))
                {
                    if (await reader.ReadAsync())
                    {
                        feeId = reader["student_fee_id"]?.ToString() ?? "";
                        amount = Convert.ToDecimal(reader["amount"]);
                    }
                }
                if (feeId != "")
                {
                    var fee = await ReadFee(db, org, feeId);
                    var paid = fee.Paid - amount;
                    if (paid < 0) paid = 0;
                    var owed = fee.Total + fee.LateFee;
                    var status = paid <= 0 ? "unpaid" : paid + 0.001m >= owed ? "paid" : "partial";
                    var update = db.GetCommand(@"
                        UPDATE student_fees SET paid_amount = @paid_amount, status = @status, updated_at = @updated_at
                        WHERE id = @id AND organization_id = @organization_id");
                    db.AddParameter(update, "paid_amount", DbTypes.Types.Decimal).Value = paid;
                    db.AddParameter(update, "status", DbTypes.Types.String).Value = status;
                    db.AddParameter(update, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(update, "id", DbTypes.Types.String).Value = feeId;
                    db.AddParameter(update, "organization_id", DbTypes.Types.String).Value = org;
                    await db.ExecuteNonQuery(update);
                }
                await db.CommitTransaction();
            }
            catch
            {
                await db.RollbackTransaction();
                throw;
            }
        }

        public async Task<string> ReceiptHtml(FeeReceiptReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await FeeAccess.RequireUserAsync(db, org, req.email);
            var logo = await SchoolLogo(db, org);
            var logoHtml = logo == "" ? "" : "<img src=\"" + WebUtility.HtmlEncode(logo) + "\" alt=\"\" style=\"height:56px\" />";
            var cmd = db.GetCommand("SELECT * FROM fee_receipts WHERE id = @id AND organization_id = @organization_id");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = req.receiptid;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                throw new AppException(AppException.ErrorCodes.BadRequest, "Receipt not found.");
            var receiptStudentId = reader["student_id"]?.ToString() ?? "";
            var receiptNumber = reader["receipt_number"]?.ToString() ?? "";
            var receiptSchoolName = reader["school_name"]?.ToString() ?? "";
            var receiptStatus = reader["status"]?.ToString() ?? "";
            var receiptCancelReason = reader["cancel_reason"]?.ToString() ?? "";
            var receiptStudentName = reader["student_name"]?.ToString() ?? "";
            var receiptClassName = reader["class_name"]?.ToString() ?? "";
            var receiptRoll = reader["roll_number"]?.ToString() ?? "";
            var receiptParentName = reader["parent_name"]?.ToString() ?? "";
            var receiptFeeHeads = reader["fee_heads"]?.ToString() ?? "";
            var receiptAmount = Convert.ToDecimal(reader["amount"]);
            var receiptAmountWords = reader["amount_words"]?.ToString() ?? "";
            var receiptMode = reader["payment_mode"]?.ToString() ?? "";
            var receiptRef = reader["payment_reference"]?.ToString() ?? "";
            var receiptPaidOn = Convert.ToDateTime(reader["paid_on"]);
            var receiptCashier = reader["cashier"]?.ToString() ?? "";
            reader.Close();

            await EnsureCallerCanReadReceiptAsync(db, org, req.email, receiptStudentId);
            receiptCashier = await DisplayCashierNameAsync(db, org, receiptCashier);
            if (string.IsNullOrWhiteSpace(receiptRoll))
                receiptRoll = await LookupStudentRollAsync(db, org, receiptStudentId) ?? "";

            var size = string.Equals(req.papersize, "A5", StringComparison.OrdinalIgnoreCase) ? "A5" : "A4";
            var cancelled = string.Equals(receiptStatus, "cancelled", StringComparison.OrdinalIgnoreCase);
            var stamp = cancelled ? "<p class=\"cancel\">Cancelled. " + WebUtility.HtmlEncode(receiptCancelReason) + "</p>" : "";
            var rollLabel = string.IsNullOrWhiteSpace(receiptRoll) ? "" : " · Roll " + WebUtility.HtmlEncode(receiptRoll);
            return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Receipt " + WebUtility.HtmlEncode(receiptNumber) +
                "</title><style>@page{size:" + size + ";margin:16mm}body{font-family:Georgia,serif;color:#111}h1{font-size:22px;margin:0}p{margin:4px 0}.cancel{color:#9b1c1c;font-weight:bold}table{width:100%;border-collapse:collapse;margin-top:12px}td{padding:6px 0;border-bottom:1px solid #ddd}</style></head><body>" +
                logoHtml + "<h1>" + WebUtility.HtmlEncode(receiptSchoolName) + "</h1><p>Fee receipt " + WebUtility.HtmlEncode(receiptNumber) + "</p>" + stamp +
                "<p>" + WebUtility.HtmlEncode(receiptStudentName) + " · " + WebUtility.HtmlEncode(receiptClassName) +
                rollLabel + "</p>" + (string.IsNullOrWhiteSpace(receiptParentName) ? "" : "<p>Parent: " + WebUtility.HtmlEncode(receiptParentName.Trim()) + "</p>") +
                "<table><tr><td>" + WebUtility.HtmlEncode(receiptFeeHeads) + "</td><td>INR " + receiptAmount.ToString("0.00", CultureInfo.InvariantCulture) + "</td></tr></table>" +
                "<p>Amount in words: " + WebUtility.HtmlEncode(receiptAmountWords) + "</p>" +
                "<p>Paid by " + WebUtility.HtmlEncode(ModeLabel(receiptMode)) +
                (string.IsNullOrWhiteSpace(receiptRef) ? "" : " · " + WebUtility.HtmlEncode(receiptRef)) +
                " on " + receiptPaidOn.ToString("d MMM yyyy", CultureInfo.InvariantCulture) + "</p>" +
                "<p>Cashier: " + WebUtility.HtmlEncode(receiptCashier) + "</p></body></html>";
        }

        public async Task<byte[]> ReceiptPdf(FeeReceiptReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await FeeAccess.RequireUserAsync(db, org, req.email);
            var cmd = db.GetCommand("SELECT * FROM fee_receipts WHERE id = @id AND organization_id = @organization_id");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = req.receiptid;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                throw new AppException(AppException.ErrorCodes.BadRequest, "Receipt not found. Refresh the list and try again.");
            var receiptStudentId = reader["student_id"]?.ToString() ?? "";
            var receiptNumber = reader["receipt_number"]?.ToString() ?? "";
            var receiptSchoolName = reader["school_name"]?.ToString() ?? "";
            var receiptStatus = reader["status"]?.ToString() ?? "";
            var receiptCancelReason = reader["cancel_reason"]?.ToString() ?? "";
            var receiptStudentName = reader["student_name"]?.ToString() ?? "";
            var receiptClassName = reader["class_name"]?.ToString() ?? "";
            var receiptRoll = reader["roll_number"]?.ToString() ?? "";
            var receiptParentName = reader["parent_name"]?.ToString() ?? "";
            var receiptFeeHeads = reader["fee_heads"]?.ToString() ?? "";
            var receiptAmount = Convert.ToDecimal(reader["amount"]);
            var receiptAmountWords = reader["amount_words"]?.ToString() ?? "";
            var receiptMode = reader["payment_mode"]?.ToString() ?? "";
            var receiptRef = reader["payment_reference"]?.ToString() ?? "";
            var receiptPaidOn = Convert.ToDateTime(reader["paid_on"]);
            var receiptCashier = reader["cashier"]?.ToString() ?? "";
            reader.Close();

            await EnsureCallerCanReadReceiptAsync(db, org, req.email, receiptStudentId);
            receiptCashier = await DisplayCashierNameAsync(db, org, receiptCashier);
            if (string.IsNullOrWhiteSpace(receiptRoll))
                receiptRoll = await LookupStudentRollAsync(db, org, receiptStudentId) ?? "";

            var document = new PdfDocument();
            var page = document.AddPage();
            page.Size = PdfSharpCore.PageSize.A4;
            var gfx = XGraphics.FromPdfPage(page);
            PdfFonts.EnsureConfigured();
            var titleFont = new XFont(PdfFonts.Family, 16, XFontStyle.Bold);
            var bodyFont = new XFont(PdfFonts.Family, 11, XFontStyle.Regular);
            double y = 40;
            void Line(string text, XFont? font = null)
            {
                gfx.DrawString(text, font ?? bodyFont, XBrushes.Black, new XRect(40, y, page.Width - 80, 20), XStringFormats.TopLeft);
                y += 18;
            }
            Line(receiptSchoolName, titleFont);
            y += 6;
            Line($"Fee receipt {receiptNumber}", titleFont);
            if (string.Equals(receiptStatus, "cancelled", StringComparison.OrdinalIgnoreCase))
                Line($"Cancelled. {receiptCancelReason}");
            y += 6;
            Line($"{receiptStudentName} · {receiptClassName}" + (string.IsNullOrWhiteSpace(receiptRoll) ? "" : $" · Roll {receiptRoll}"));
            if (!string.IsNullOrWhiteSpace(receiptParentName))
                Line($"Parent: {receiptParentName.Trim()}");
            Line($"{receiptFeeHeads}: INR {receiptAmount.ToString("0.00", CultureInfo.InvariantCulture)}");
            Line($"Amount in words: {receiptAmountWords}");
            Line($"Paid by {ModeLabel(receiptMode)}" + (string.IsNullOrWhiteSpace(receiptRef) ? "" : $" · {receiptRef}") +
                 $" on {receiptPaidOn.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}");
            Line($"Cashier: {receiptCashier}");
            using var stream = new MemoryStream();
            document.Save(stream, false);
            return stream.ToArray();
        }

        public async Task<List<FeeReceiptRow>> Receipts(FeeDuesReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var sql = @"
                SELECT id, receipt_number, student_id, student_name, class_name, COALESCE(roll_number, '') AS roll_number, fee_heads,
                       payment_mode, payment_reference, paid_on, amount, status, cashier
                FROM fee_receipts
                WHERE organization_id = @organization_id";
            if (!string.IsNullOrWhiteSpace(req.studentid))
                sql += " AND student_id = @student_id";
            if (!string.IsNullOrWhiteSpace(req.search))
                sql += @" AND (
                    LOWER(receipt_number) LIKE @q
                    OR LOWER(student_name) LIKE @q
                    OR LOWER(class_name) LIKE @q
                    OR LOWER(fee_heads) LIKE @q
                    OR LOWER(COALESCE(payment_reference, '')) LIKE @q
                )";
            sql += " ORDER BY paid_on DESC, created_at DESC LIMIT 200";
            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            if (!string.IsNullOrWhiteSpace(req.studentid))
                db.AddParameter(cmd, "student_id", DbTypes.Types.String).Value = req.studentid.Trim();
            if (!string.IsNullOrWhiteSpace(req.search))
                db.AddParameter(cmd, "q", DbTypes.Types.String).Value = $"%{req.search.Trim().ToLowerInvariant()}%";

            var rows = new List<FeeReceiptRow>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                rows.Add(new FeeReceiptRow
                {
                    receiptid = reader["id"]?.ToString() ?? "",
                    receiptnumber = reader["receipt_number"]?.ToString() ?? "",
                    studentid = reader["student_id"]?.ToString() ?? "",
                    studentname = reader["student_name"]?.ToString() ?? "",
                    classname = reader["class_name"]?.ToString() ?? "",
                    rollnumber = reader["roll_number"]?.ToString() ?? "",
                    feeheads = reader["fee_heads"]?.ToString() ?? "",
                    paymentmode = ModeLabel(reader["payment_mode"]?.ToString() ?? ""),
                    paymentreference = reader["payment_reference"]?.ToString() ?? "",
                    paidon = reader["paid_on"] == DBNull.Value
                        ? ""
                        : Convert.ToDateTime(reader["paid_on"]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    amount = reader["amount"] == DBNull.Value ? 0m : Convert.ToDecimal(reader["amount"]),
                    status = reader["status"]?.ToString() ?? "issued",
                    cashier = reader["cashier"]?.ToString() ?? "",
                });
            }
            // The list reader must be closed before the next query on this connection.
            reader.Close();
            foreach (var row in rows)
                row.cashier = await DisplayCashierNameAsync(db, org, row.cashier);
            return rows;
        }

        private static async Task EnsureCallerCanReadReceiptAsync(IDb db, string orgId, string? email, string receiptStudentId)
        {
            var caller = await FeeAccess.RequireUserAsync(db, orgId, email);
            await FeeAccess.RequireReceiptReaderAsync(db, orgId, caller, receiptStudentId);
        }

        public async Task<List<FeeStudentOption>> StudentsForClass(FeeDuesReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            var year = AcademicYearScope.Require(req.academicyear);
            if (string.IsNullOrWhiteSpace(req.classid))
                return new List<FeeStudentOption>();
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var students = await ClassStudents(db, org, req.classid, year);
            return students
                .Select(student => new FeeStudentOption { id = student.Id, name = student.Name })
                .OrderBy(student => student.name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public async Task<List<FeeDueRow>> Dues(FeeDuesReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            // Days late = 0 lists every outstanding fee (including ones not due yet) with its due date;
            // a positive value narrows the list to fees at least that many days late.
            return await ReadDues(db, org, req, onlyDue: req.overduedays > 0);
        }

        public async Task<(byte[] Bytes, string FileName)> DuesExcel(FeeDuesReq req)
        {
            var rows = await Dues(req);
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("Dues");
            var headers = new[] { "Student", "Class", "Fee", "Due date", "Days late", "Balance" };
            for (var i = 0; i < headers.Length; i++) sheet.Cell(1, i + 1).Value = headers[i];
            var line = 2;
            foreach (var row in rows)
            {
                sheet.Cell(line, 1).Value = row.studentname;
                sheet.Cell(line, 2).Value = row.classname;
                sheet.Cell(line, 3).Value = row.title;
                sheet.Cell(line, 4).Value = string.IsNullOrWhiteSpace(row.duedate) ? "" : DateTime.ParseExact(row.duedate, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
                sheet.Cell(line, 5).Value = row.overduedays;
                sheet.Cell(line, 6).Value = row.balance;
                line++;
            }
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return (stream.ToArray(), "Fee-dues.xlsx");
        }

        public async Task<int> SendReminders(FeeDuesReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            
            // Check if the new columns exist (backward compatibility)
            var hasNewColumns = await CheckSchoolNoticesColumnsExist(db);
            // Before the audience migration runs, 'parent' is rejected by the CHECK constraint; fall back to a
            // student-targeted notice (guardians of that student still see it).
            var reminderAudience = await SchoolNoticeSchema.ParentAudienceAllowedAsync(db) ? "parent" : "student";
            
            // Reminders only go out for fees that are actually due (today or earlier).
            var rows = await ReadDues(db, org, req, onlyDue: true);
            var school = await SchoolName(db, org);
            var academicYear = string.IsNullOrWhiteSpace(req.academicyear) ? "" : req.academicyear.Trim();
            var actor = string.IsNullOrWhiteSpace(req.email) ? "system" : req.email.Trim();
            var sent = 0;
            foreach (var row in rows)
            {
                var title = "Fee reminder · " + row.studentname;
                var body = row.studentname + " (" + row.classname + ") has a fee due of INR " +
                           row.balance.ToString("0.00", CultureInfo.InvariantCulture) +
                           " for " + row.title + ". Please pay at the school office. – " + school;
                var noticeId = Guid.NewGuid().ToString();
                
                DbCommand notice;
                if (hasNewColumns)
                {
                    notice = db.GetCommand(@"
                        INSERT INTO school_notices (
                            id, organization_id, academic_year, title, body, audience,
                            student_id, class_id, class_name, publish_from, publish_to, is_active,
                            created_at, updated_at, created_by, updated_by
                        ) VALUES (
                            @id, @organization_id, @academic_year, @title, @body, @audience,
                            @student_id, @class_id, @class_name, @publish_from, NULL, true,
                            @created_at, @updated_at, @actor, @actor
                        )
                        ON CONFLICT (id) DO NOTHING");
                    db.AddParameter(notice, "id", DbTypes.Types.String).Value = noticeId;
                    db.AddParameter(notice, "organization_id", DbTypes.Types.String).Value = org;
                    db.AddParameter(notice, "academic_year", DbTypes.Types.String).Value = academicYear;
                    db.AddParameter(notice, "title", DbTypes.Types.String).Value = title;
                    db.AddParameter(notice, "body", DbTypes.Types.String).Value = body;
                    db.AddParameter(notice, "audience", DbTypes.Types.String).Value = reminderAudience;
                    db.AddParameter(notice, "student_id", DbTypes.Types.String).Value = row.studentid ?? "";
                    db.AddParameter(notice, "class_id", DbTypes.Types.String).Value = req.classid ?? "";
                    db.AddParameter(notice, "class_name", DbTypes.Types.String).Value = row.classname ?? "";
                    db.AddParameter(notice, "publish_from", DbTypes.Types.Date).Value = DateTime.UtcNow.Date;
                    db.AddParameter(notice, "created_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(notice, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(notice, "actor", DbTypes.Types.String).Value = actor;
                }
                else
                {
                    // Fallback for old schema without student_id, class_id, class_name columns
                    notice = db.GetCommand(@"
                        INSERT INTO school_notices (
                            id, organization_id, academic_year, title, body, audience,
                            publish_from, publish_to, is_active,
                            created_at, updated_at, created_by, updated_by
                        ) VALUES (
                            @id, @organization_id, @academic_year, @title, @body, @audience,
                            @publish_from, NULL, true,
                            @created_at, @updated_at, @actor, @actor
                        )
                        ON CONFLICT (id) DO NOTHING");
                    db.AddParameter(notice, "id", DbTypes.Types.String).Value = noticeId;
                    db.AddParameter(notice, "organization_id", DbTypes.Types.String).Value = org;
                    db.AddParameter(notice, "academic_year", DbTypes.Types.String).Value = academicYear;
                    db.AddParameter(notice, "title", DbTypes.Types.String).Value = title;
                    db.AddParameter(notice, "body", DbTypes.Types.String).Value = body;
                    db.AddParameter(notice, "audience", DbTypes.Types.String).Value = reminderAudience;
                    db.AddParameter(notice, "publish_from", DbTypes.Types.Date).Value = DateTime.UtcNow.Date;
                    db.AddParameter(notice, "created_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(notice, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(notice, "actor", DbTypes.Types.String).Value = actor;
                }
                
                await db.ExecuteNonQuery(notice);
                sent++;
            }
            if (sent > 0)
                cache?.Invalidate(org, CampuszaCache.Notices);
            return sent;
        }

        private static async Task<bool> CheckSchoolNoticesColumnsExist(IDb db)
        {
            try
            {
                var cmd = db.GetCommand(@"
                    SELECT column_name 
                    FROM information_schema.columns 
                    WHERE table_name = 'school_notices' 
                      AND column_name IN ('student_id', 'class_id', 'class_name')");
                using var reader = await db.Execute(cmd);
                var count = 0;
                while (await reader.ReadAsync())
                {
                    count++;
                }
                return count == 3;
            }
            catch
            {
                return false;
            }
        }

        public async Task<FeeDayReport> Daily(FeeDuesReq req)
        {
            var org = await organizationIdResolver.RequireTrustedAsync(req.organizationid, req.email);
            await FeeAccess.RequireAdminAsync(dbprovider, org, req.email);
            var day = FeeDate.Unspecified(ParseDate(req.date)) ?? DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Unspecified);
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var report = new FeeDayReport { date = day.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) };
            var cmd = db.GetCommand(@"
                SELECT p.payment_mode, p.cashier, p.amount
                FROM fee_payments p
                JOIN fee_receipts r ON r.id = p.receipt_id
                WHERE p.organization_id = @organization_id AND p.paid_on = @paid_on AND r.status = 'issued'");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            db.AddParameter(cmd, "paid_on", DbTypes.Types.Date).Value = day;
            var modes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            var cashiers = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                var amount = Convert.ToDecimal(reader["amount"]);
                var mode = ModeLabel(reader["payment_mode"]?.ToString() ?? "");
                var cashier = reader["cashier"]?.ToString() ?? "";
                modes[mode] = modes.GetValueOrDefault(mode) + amount;
                cashiers[cashier] = cashiers.GetValueOrDefault(cashier) + amount;
                report.total += amount;
            }
            report.bymode = modes.Select(pair => new FeeDayBucket { label = pair.Key, amount = pair.Value }).ToList();
            report.bycashier = cashiers.Select(pair => new FeeDayBucket { label = pair.Key, amount = pair.Value }).ToList();
            return report;
        }

        private async Task<List<FeeDueRow>> ReadDues(IDb db, string org, FeeDuesReq req, bool onlyDue)
        {
            var sql = @"
                SELECT f.id, f.student_id, f.student_name, f.class_name, f.fee_type, f.title, f.due_date,
                       f.total_amount, f.paid_amount, f.late_fee, COALESCE(s.parent_guardian_phone, '') AS parent_phone
                FROM student_fees f
                LEFT JOIN students s ON s.id = f.student_id
                WHERE f.organization_id = @organization_id AND f.is_active = true
                  AND f.status NOT IN ('paid', 'waived')";
            if (onlyDue)
                sql += " AND f.due_date IS NOT NULL AND f.due_date <= CURRENT_DATE - @overdue";
            if (!string.IsNullOrWhiteSpace(req.classid))
                sql += " AND f.class_id = @class_id";
            if (!string.IsNullOrWhiteSpace(req.feehead))
                sql += " AND f.fee_type = @fee_head";
            if (!string.IsNullOrWhiteSpace(req.academicyear))
                sql += " AND " + AcademicYearScope.MatchSql("f.academic_year");
            sql += " ORDER BY f.due_date NULLS LAST, f.student_name";
            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            if (onlyDue)
                db.AddParameter(cmd, "overdue", DbTypes.Types.Integer).Value = req.overduedays < 0 ? 0 : req.overduedays;
            if (!string.IsNullOrWhiteSpace(req.classid))
                db.AddParameter(cmd, "class_id", DbTypes.Types.String).Value = req.classid;
            if (!string.IsNullOrWhiteSpace(req.feehead))
                db.AddParameter(cmd, "fee_head", DbTypes.Types.String).Value = req.feehead.Trim().ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(req.academicyear))
                db.AddParameter(cmd, "academic_year", DbTypes.Types.String).Value = req.academicyear.Trim();
            var rows = new List<FeeDueRow>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                DateTime? due = reader["due_date"] == DBNull.Value ? null : Convert.ToDateTime(reader["due_date"]).Date;
                var today = DateTime.Today;
                var balance = Convert.ToDecimal(reader["total_amount"]) + Convert.ToDecimal(reader["late_fee"]) - Convert.ToDecimal(reader["paid_amount"]);
                if (balance <= 0) continue;
                rows.Add(new FeeDueRow
                {
                    studentfeeid = reader["id"]?.ToString() ?? "",
                    studentid = reader["student_id"]?.ToString() ?? "",
                    studentname = reader["student_name"]?.ToString() ?? "",
                    classname = reader["class_name"]?.ToString() ?? "",
                    parentphone = reader["parent_phone"]?.ToString() ?? "",
                    feehead = HeadLabel(reader["fee_type"]?.ToString() ?? ""),
                    title = reader["title"]?.ToString() ?? "",
                    duedate = due?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                    overduedays = due.HasValue ? Math.Max(0, (today - due.Value).Days) : 0,
                    duestatus = !due.HasValue ? "no-due-date" : due.Value < today ? "overdue" : due.Value == today ? "due-today" : "upcoming",
                    balance = balance,
                });
            }
            return rows;
        }

        private static List<(DateTime due, decimal amount)> BuildInstalments(FeePlanReq req)
        {
            var rows = new List<(DateTime due, decimal amount)>();
            foreach (var item in req.instalments ?? new List<FeeInstalmentInput>())
            {
                var due = FeeDate.Unspecified(ParseDate(item.duedate));
                if (!due.HasValue || item.amount <= 0)
                    continue;
                rows.Add((due.Value, item.amount));
            }
            if (rows.Count > 0)
                return rows;
            var first = FeeDate.Unspecified(ParseDate(req.instalments?.FirstOrDefault()?.duedate));
            if (!first.HasValue)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter at least one due date, like 01-06-2026.");
            var count = (req.frequency ?? "").ToLowerInvariant() switch
            {
                "monthly" => 12,
                "quarterly" => 4,
                _ => 1,
            };
            var step = (req.frequency ?? "").ToLowerInvariant() == "quarterly" ? 3 : 1;
            var share = decimal.Round(req.amount / count, 2, MidpointRounding.AwayFromZero);
            var used = 0m;
            for (var i = 0; i < count; i++)
            {
                var amount = i == count - 1 ? req.amount - used : share;
                used += amount;
                rows.Add((first.Value.AddMonths(i * step), amount));
            }
            return rows;
        }

        private static DateTime? ParseDate(string? value)
        {
            var text = (value ?? "").Trim();
            if (text.Length >= 10 && text[4] == '-')
                text = text[..10];
            string[] formats = { "yyyy-MM-dd", "dd-MM-yyyy", "d-M-yyyy", "dd/MM/yyyy" };
            if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return date;
            return null;
        }

        private async Task<string> ClassLabel(IDb db, string org, string classId)
        {
            var cmd = db.GetCommand("SELECT name, grade, section FROM classes WHERE id = @id AND organization_id = @organization_id");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = classId;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                throw new AppException(AppException.ErrorCodes.BadRequest, "That class was not found.");
            var name = reader["name"]?.ToString() ?? "";
            var grade = await ReferenceName(db, org, reader["grade"]?.ToString() ?? "");
            var section = await ReferenceName(db, org, reader["section"]?.ToString() ?? "");
            if (!string.IsNullOrWhiteSpace(grade) && !string.IsNullOrWhiteSpace(section))
                return grade + "-" + section;
            return name;
        }

        private static async Task<string> ReferenceName(IDb db, string org, string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !id.All(char.IsDigit))
                return id;
            var cmd = db.GetCommand("SELECT name FROM reference_values WHERE id::text = @id AND is_active = true AND (organization_id = @organization_id OR COALESCE(organization_id, '') = '') LIMIT 1");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = id;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            using var reader = await db.Execute(cmd);
            if (await reader.ReadAsync())
                return reader["name"]?.ToString() ?? id;
            return id;
        }

        private sealed class PlanRow
        {
            public string ClassId = "";
            public string ClassName = "";
            public string Year = "";
            public string Head = "";
            public string Title = "";
            public decimal LateFee;
        }

        private sealed class StudentRow
        {
            public string Id = "";
            public string Name = "";
            public string EnrollmentId = "";
            public string TermId = "";
            public string TermName = "";
        }

        private sealed class FeeRow
        {
            public string Id = "";
            public string StudentId = "";
            public string StudentName = "";
            public string ClassName = "";
            public string Title = "";
            public string Roll = "";
            public string ParentName = "";
            public decimal Total;
            public decimal Paid;
            public decimal LateFee;
            public DateTime? Due;
        }

        private static async Task<PlanRow> ReadPlan(IDb db, string org, string planId)
        {
            var cmd = db.GetCommand("SELECT class_id, class_name, academic_year, fee_head, title, late_fee FROM fee_plans WHERE id = @id AND organization_id = @organization_id AND is_active = true");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = planId;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                throw new AppException(AppException.ErrorCodes.BadRequest, "Fee plan not found.");
            return new PlanRow
            {
                ClassId = reader["class_id"]?.ToString() ?? "",
                ClassName = reader["class_name"]?.ToString() ?? "",
                Year = reader["academic_year"]?.ToString() ?? "",
                Head = reader["fee_head"]?.ToString() ?? "",
                Title = reader["title"]?.ToString() ?? "",
                LateFee = Convert.ToDecimal(reader["late_fee"]),
            };
        }

        private static async Task<List<(DateTime due, decimal amount)>> ReadInstalments(IDb db, string org, string planId)
        {
            var cmd = db.GetCommand("SELECT due_date, amount FROM fee_plan_instalments WHERE plan_id = @id AND organization_id = @organization_id AND is_active = true ORDER BY sequence_no");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = planId;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            var rows = new List<(DateTime due, decimal amount)>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
                rows.Add((DateTime.SpecifyKind(Convert.ToDateTime(reader["due_date"]).Date, DateTimeKind.Unspecified), Convert.ToDecimal(reader["amount"])));
            return rows;
        }

        private static async Task<List<StudentRow>> ClassStudents(IDb db, string org, string classId, string year)
        {
            var cmd = db.GetCommand(@"
                SELECT s.id, s.full_name, e.id AS enrollment_id, e.term_id, e.term_name
                FROM student_enrollments e
                JOIN students s ON s.id = e.student_id
                WHERE e.organization_id = @organization_id AND e.class_id = @class_id
                  AND e.is_current = true AND e.is_active = true AND s.is_active = true
                  AND " + AcademicYearScope.MatchSql("e.academic_year"));
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            db.AddParameter(cmd, "class_id", DbTypes.Types.String).Value = classId;
            db.AddParameter(cmd, "academic_year", DbTypes.Types.String).Value = year;
            var rows = new List<StudentRow>();
            using var reader = await db.Execute(cmd);
            while (await reader.ReadAsync())
            {
                rows.Add(new StudentRow
                {
                    Id = reader["id"]?.ToString() ?? "",
                    Name = reader["full_name"]?.ToString() ?? "",
                    EnrollmentId = reader["enrollment_id"]?.ToString() ?? "",
                    TermId = reader["term_id"]?.ToString() ?? "",
                    TermName = reader["term_name"]?.ToString() ?? "",
                });
            }
            return rows;
        }

        private static async Task<decimal> ConcessionLeft(IDb db, string org, string studentId, string planId)
        {
            var cmd = db.GetCommand(@"
                SELECT COALESCE(SUM(amount), 0) FROM fee_concessions
                WHERE organization_id = @organization_id AND student_id = @student_id AND is_active = true
                  AND (plan_id = @plan_id OR COALESCE(plan_id, '') = '')");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            db.AddParameter(cmd, "student_id", DbTypes.Types.String).Value = studentId;
            db.AddParameter(cmd, "plan_id", DbTypes.Types.String).Value = planId;
            using var reader = await db.Execute(cmd);
            if (await reader.ReadAsync())
                return Convert.ToDecimal(reader[0]);
            return 0;
        }

        private static async Task<bool> FeeExists(IDb db, string org, string studentId, string planId, DateTime due)
        {
            var cmd = db.GetCommand(@"
                SELECT 1 FROM student_fees
                WHERE organization_id = @organization_id AND student_id = @student_id AND fee_plan_id = @plan_id
                  AND due_date = @due_date AND is_active = true LIMIT 1");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            db.AddParameter(cmd, "student_id", DbTypes.Types.String).Value = studentId;
            db.AddParameter(cmd, "plan_id", DbTypes.Types.String).Value = planId;
            db.AddParameter(cmd, "due_date", DbTypes.Types.Date).Value = due;
            using var reader = await db.Execute(cmd);
            return await reader.ReadAsync();
        }

        private static async Task<FeeRow> ReadFee(IDb db, string org, string feeId)
        {
            var cmd = db.GetCommand(@"
                SELECT f.id, f.student_id, f.student_name, f.class_name, f.title, f.total_amount, f.paid_amount, f.late_fee, f.due_date,
                       COALESCE(e.roll_number::text, '') AS roll_number, COALESCE(s.parent_guardian_name, '') AS parent_name
                FROM student_fees f
                LEFT JOIN students s ON s.id = f.student_id
                LEFT JOIN student_enrollments e ON e.id = f.enrollment_id
                WHERE f.id = @id AND f.organization_id = @organization_id AND f.is_active = true");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = feeId;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                throw new AppException(AppException.ErrorCodes.BadRequest, "Fee row not found.");
            return new FeeRow
            {
                Id = reader["id"]?.ToString() ?? "",
                StudentId = reader["student_id"]?.ToString() ?? "",
                StudentName = reader["student_name"]?.ToString() ?? "",
                ClassName = reader["class_name"]?.ToString() ?? "",
                Title = reader["title"]?.ToString() ?? "",
                Total = Convert.ToDecimal(reader["total_amount"]),
                Paid = Convert.ToDecimal(reader["paid_amount"]),
                LateFee = Convert.ToDecimal(reader["late_fee"]),
                Due = reader["due_date"] == DBNull.Value ? null : Convert.ToDateTime(reader["due_date"]),
                Roll = reader["roll_number"]?.ToString() ?? "",
                ParentName = reader["parent_name"]?.ToString() ?? "",
            };
        }

        private static async Task<string> SchoolName(IDb db, string org)
        {
            var cmd = db.GetCommand("SELECT name FROM organizations WHERE id = @id");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = org;
            using var reader = await db.Execute(cmd);
            if (await reader.ReadAsync())
                return reader["name"]?.ToString() ?? "School";
            return "School";
        }

        private static async Task<string> SchoolLogo(IDb db, string org)
        {
            var cmd = db.GetCommand("SELECT COALESCE(logo_url, '') AS logo_url FROM organizations WHERE id = @id");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = org;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                return "";
            var logo = reader["logo_url"]?.ToString() ?? "";
            if (logo.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || logo.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || logo.StartsWith("/", StringComparison.Ordinal))
                return logo;
            return "";
        }

        private static async Task<string> NextReceiptNumber(IDb db, string org)
        {
            var cmd = db.GetCommand(@"
                INSERT INTO fee_receipt_series (organization_id, next_number) VALUES (@organization_id, 2)
                ON CONFLICT (organization_id) DO UPDATE SET next_number = fee_receipt_series.next_number + 1
                RETURNING next_number - 1");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            using var reader = await db.Execute(cmd);
            await reader.ReadAsync();
            var number = Convert.ToInt32(reader[0]);
            return "R-" + number.ToString("00000", CultureInfo.InvariantCulture);
        }

        private static string HeadLabel(string head) => head.ToLowerInvariant() switch
        {
            "tuition" => "Tuition",
            "transport" => "Transport",
            "admission" => "Admission",
            "exam" => "Exam",
            _ => "Other",
        };

        private static string ModeLabel(string mode) => mode.ToLowerInvariant() switch
        {
            "upi" => "UPI",
            "cheque" => "Cheque",
            "bank_transfer" => "Bank transfer",
            "card" => "Card",
            _ => "Cash",
        };

        private static async Task<string> ResolvePersonNameAsync(IDb db, string org, string? email)
        {
            var trimmed = (email ?? "").Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) return "Cashier";
            var cmd = db.GetCommand(@"
                SELECT COALESCE(
                    NULLIF(TRIM(s.full_name), ''),
                    NULLIF(TRIM(CONCAT_WS(' ', s.first_name, s.last_name)), ''),
                    NULLIF(TRIM(u.username), ''),
                    u.email) AS display_name
                FROM users u
                LEFT JOIN staff s ON s.organization_id = u.organization_id
                  AND (s.id = u.profile_id OR lower(COALESCE(s.email, '')) = lower(u.email))
                WHERE u.organization_id = @organization_id
                  AND lower(u.email) = lower(@email)
                  AND u.is_active = true
                LIMIT 1");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = trimmed;
            using var reader = await db.Execute(cmd);
            if (await reader.ReadAsync())
            {
                var name = reader["display_name"]?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            return trimmed.Contains('@') ? trimmed.Split('@')[0] : trimmed;
        }

        private static async Task<string> DisplayCashierNameAsync(IDb db, string org, string raw)
        {
            var value = (raw ?? "").Trim();
            if (string.IsNullOrWhiteSpace(value)) return "Cashier";
            if (!value.Contains('@')) return value;
            return await ResolvePersonNameAsync(db, org, value);
        }

        private static async Task<string?> LookupStudentRollAsync(IDb db, string org, string studentId)
        {
            if (string.IsNullOrWhiteSpace(studentId)) return null;
            var cmd = db.GetCommand(@"
                SELECT COALESCE(roll_number::text, '') AS roll_number
                FROM student_enrollments
                WHERE organization_id = @organization_id
                  AND student_id = @student_id
                  AND is_active = true
                ORDER BY is_current DESC, joined_date DESC NULLS LAST
                LIMIT 1");
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = org;
            db.AddParameter(cmd, "student_id", DbTypes.Types.String).Value = studentId;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync()) return null;
            var roll = reader["roll_number"]?.ToString()?.Trim();
            return string.IsNullOrWhiteSpace(roll) ? null : roll;
        }
    }
}
