# Campusza — Business rules by screen

> **Living document.** When you change a feature, workflow, or validation rule, update the matching section here in the same change.  
> Last updated: 2026-12-23

---

## Screens by role (navigation)

Source of truth for sidebar: `frontend/src/config/navigation.tsx`.  
Routes: `frontend/src/App.tsx`.

### Login redirect (`/signin`)

| Role from API | Redirect after login |
|---------------|----------------------|
| `admin`, `admin_staff` | `/admin` or `/admin/onboarding` if setup incomplete |
| `staff` | `/staff` |
| **Staff profile job role `administrator`** | Login and staff save set **`users.role`** to **`admin_staff`** (admin app, not `/staff`). Primary org **`admin`** from signup is unchanged. |
| `student` | `/student` or `/parent` (guardian view) — one login: mobile + DOB on `/signin` → **Student & parent** tab |
| `parent` | `/parent` (legacy school-issued parent **email** on Staff tab only; multi-child links) |

**Route guard:** Admin, staff, student, and **parent** app URLs require a signed-in `campusza_user` session that includes a JWT. Login stores the token with email/role/org. Every API call sends `Authorization: Bearer`. The server trusts the token and the matching user row, not a client-supplied email or another school's organization id. A missing or invalid token returns 401 and the app returns to `/signin`. Opening a protected URL while signed out sends you to **`/signin`** and returns you to that URL after login when the role allows it. Already signed in → **`/signin`** redirects into the app. **`/`** (marketing home) also redirects into the app when a session exists. **Sign out** clears the signed-in user. The sidebar academic year stays in the browser. The old Analytics address (`/admin/batch-analytics` and its batch id) is not kept; it opens the dashboard, and sign-in does not return there.

### Admin (`admin` / `admin_staff`)

**Sidebar** — collapsible groups (`AdminSidebarNavMenu`); active route highlighted; parent group auto-expands. **Dashboard** is a top-level link. **Settings** and **My Profile** live under the **Administration** group (same pattern as other sections). The **Academic year** list at the top shows each year **once**, and only years that belong to the signed-in school or college.

| Group | Label | Route | Notes |
|-------|--------|--------|--------|
| *(top)* | Dashboard | `/admin` | Today at a glance. The sidebar year chooses which classes appear. |
| People | Classes | `/admin/classes` | College menu says **Sections**. One group of students for the sidebar year. |
| People | Students | `/admin/students` | Roster; edit at `/admin/students/:id/:tab` |
| People | Staff | `/admin/staff` | |
| People | Fees | `/admin/fees` | Org-wide `student_fees` by year/term/class |
| People | Move students | `/admin/promotion` | **School only.** Next grade, or one student to another class. Hidden for college. |
| **College** | Courses | `/admin/courses` | College or university only. The degree and its subjects. |
| **College** | Batches | `/admin/admission-batches` | One course plus the year students joined. |
| **College** | Next semester | `/admin/academic-progress` | Move a batch to the next semester. |
| Day plan | Period times | `/admin/bell-schedule` | Set period start and end times before the timetable. |
| Day plan | Class timetable | `/admin/schedule` | Weekly class grid, leave, and substitutes. |
| Day plan | Holidays | `/admin/calendar` | Closed days and half days for a term. Old `/admin/school-calendar` redirects here. |
| **Exams** | Exams | `/admin/exams` | Series, sessions, seating |
| **Exams** | Marks | `/admin/exam-marks` | Class registers & publish |
| **Exams** | Approvals | `/admin/approvals` | Submitted class registers awaiting owner Approve |
| Daily work | Attendance | `/admin/attendance` | |
| Daily work | Homework | `/admin/homework` | |
| More | Notices | `/admin/notifications` | Messages for everyone, staff, or students. |
| More | Download | `/admin/reports` | School: one Excel file per academic year. College: one Excel file after a course duration is complete. |
| More | Settings | `/admin/settings` | **`admin` only**. `admin_staff` is sent back to the dashboard if they open this URL. |
| More | My Profile | `/admin/profile` | Also in user dropdown |

**Routes without sidebar** (direct URL / in-app links)

| Route | Purpose |
|--------|---------|
| `/admin/onboarding` | First-time setup; auto-redirect until complete |
| `/admin/students/:id` | Student detail |
| `/admin/class-config` | Fees, documents, class config |
| `/admin/rooms`, `/admin/exam-rooms`, `/admin/terms` | Redirect to **Settings → References** (`?tab=references&ref=rooms` or `ref=terms`) |
| `/admin/exams/:seriesId` | Exam series detail — subject sessions & combined classes |

### Staff (`staff`)

**Sidebar menu**

| Label | Route |
|-------|--------|
| Dashboard | `/staff` |
| Classes & attendance | `/staff/classes` | Attendance + homework per selected class |
| Timetable | `/staff/schedule` | |
| Homework | `/staff/classes?tab=homework` | Same page as classes; homework tab |
| Students | `/staff/students` |
| Exam marks | `/staff/exam-marks` | |
| Notices | `/staff/notifications` | Calendar today + notices |
| Profile | `/staff/profile` |

**Routes without sidebar**

| Route | Purpose |
|--------|---------|
| `/staff/attendance` | Standalone attendance (also embedded in Classes) |
| `/staff/students/:studentId` | Student detail |
| `/staff/grades` | Grades & assessment components |
| `/staff/documents` | Document requirements list |
| `/staff/documents/:documentId/students` | Per-student document status |

### Student (`student`)

**Navigation:** Desktop sidebar and the mobile bottom bar use the same items: **Home, Schedule, Homework, Exams, Results, Profile**. Notices stay on `/student/notifications`.

| Label | Route |
|-------|--------|
| Home | `/student` |
| Schedule | `/student/timetable` |
| Homework | `/student/homework` |
| Exams | `/student/exams` |
| Results | `/student/exam-results` |
| Profile | `/student/profile` |

**Status:** Learning dashboard at **`/student`**; homework-by-date, timetable, exams, results, notifications remain on their routes.

### Parent (`parent`)

**Navigation:** Home, Schedule, Attendance, Homework, Fees, Results, and Profile are in the menu. Exam dates and notices stay on `/parent/exams` and `/parent/notifications`.

| Label | Route |
|-------|--------|
| Home (dashboard) | `/parent` |
| Schedule | `/parent/schedule` |
| Attendance | `/parent/attendance` |
| Homework | `/parent/homework` |
| Fees | `/parent/fees` |
| Results | `/parent/results` |
| Profile | `/parent/profile` |

**Also (URL / dashboard links):** `/parent/exams`, `/parent/notifications`.

**Rules:**
- **Default (one login per student):** Student admission creates **`users.role = student`** (mobile + DOB). The same login opens the **student app** or **parent (guardian) view** on `/signin` → **Student & parent** (mobile + DOB). Parent APIs accept **`student`** role for the user’s own **`profile_id`** (that student only).
- **Optional legacy:** Separate **`users.role = parent`** (email + password via **Staff** tab) with **`parent_student_links`** for multiple children — student detail → **Parents** tab → **Parent portal access**.
- Linked-child APIs: legacy parents need an **active link** per child; student-log-in guardians are scoped to **self** only.
- Server resolves parent from **session email** + org; validates **`studentid`** against links — never trusts client user ids.
- Notices: same feed as students (**`all`** + **`student`** audience). Fees: **read-only** active **`student_fees`** lines + profile plan; no payments.
- Exam **results**: **`Results Published`** series only (same as student results API rules).

### Public

| Route | Purpose |
|--------|---------|
| `/` | Landing |
| `/signin` | Sign in |
| `/auth/forgot-password` | Request password reset email |
| `/auth/reset-password` | Set new password from email link (`?token=`) |
| `/auth/setup-password` | First-time password + email OTP (`?token=`) |
| `/register` | Organization signup |

### Feature matrix (quick reference)

| Feature | Admin | Staff | Student | Parent |
|---------|-------|-------|---------|--------|
| School dashboard | ✅ | ✅ | ❌ | ✅ linked children |
| All students | ✅ | Own classes only | ❌ | ❌ |
| Staff management | ✅ | ❌ | ❌ | ❌ |
| Classes / terms / calendar | ✅ | ❌ | ❌ | ❌ |
| Timetable & substitutes | ✅ | Own schedule | Own class | ✅ linked child |
| Attendance | ✅ school-wide | ✅ own classes | ❌ | ✅ read-only linked child |
| Homework | ✅ overview | ✅ assign | ✅ by date | ✅ read-only linked child |
| Exam results | ✅ publish | ✅ entry | ✅ published | ✅ published linked child |
| Grades | ❌ | ✅ URL only | ❌ | ❌ |
| Documents | ❌ | ✅ URL only | ❌ | ❌ |
| Reports / class config | ✅ URL only | ❌ | ❌ | ❌ |
| Settings | ✅ | ❌ | ❌ | ❌ |
| Fees (read-only) | ✅ config | ❌ | ❌ | ✅ profile + class config |

---

## How to use this file

| Column | Meaning |
|--------|---------|
| **Route** | URL in school-hub |
| **Who** | Admin / Staff / Student / Public |
| **Purpose** | What the screen is for |
| **Rules** | Business logic, constraints, and edge cases |

---

## Dashboard intelligence rules (admin + staff)

Shared backend rules (`DashboardRules` / `DashboardInsightService`). Dates use **organization timezone** (`organizations.settings.timezone`, default `Asia/Kolkata`).

| Rule | Value |
|------|--------|
| Low attendance threshold | **&lt; 85%** over **30 calendar days** |
| Attendance rate denominator | **Recorded** student days only: present + absent + late |
| Minimum recorded days | **5** — below this, student is **not** flagged (admin shows insufficient-data count) |
| Present statuses | `present`, `ref_att_stat_001` |
| Absent statuses | `absent`, `ref_att_stat_002` |
| Academic risk | Latest **`Results Published`** exam series; weak if overall **&lt; 40%** **or** any **Present** subject below passing marks (`ExamResultsCalculator`) |
| Staff absent today | **`staff_leaves.status = approved`** overlapping org-local today |
| Class attendance complete | Every eligible enrolled student has **`attendanceid`** for that date (bulk attendance workflow) |
| Teacher marks pending | Register **`Draft`** only |
| Homework follow-up | `homework_assignments.status = assigned`, due ≤ today or (no due date and assigned ≤ today − 7 days) |

---

## Public & auth

### `/` — Landing
- **Who:** Public
- **Purpose:** Marketing / entry to sign in or register.

### `/signin`
- **Who:** Public
- **Purpose:** Login; session stored for API calls (`campusza_user` in localStorage).
- **Rules:** A sign-in with no email or password returns "Email and password are required." A sign-in with no mobile or password returns "Mobile number and password are required." Staff tab: enter email — if the account still needs a password, the page shows **Set password** (emails a link on this screen; no separate forgot-password steps). After setting password via the email link, use **I set my password — sign in** to show the password field. Normal accounts see email + password and **Sign In**; **Forgot your password?** sends a reset link inline (same email API). **Public copy is neutral** (not school/college from cache, and signed-out pages do not call `/college/Institution`): “Sign in to your Campusza dashboard”, `you@example.com`, “Teachers and faculty: use the invite email you received” (switching only when the typed email resolves to a known school or college account), tab **Student & guardian**. Students & guardians: enter mobile — `User/CheckMobile` checks whether a PIN was already set (`pin_required`) or DOB is still active (`dob_required`), showing the matching input with an explicit **Already set a PIN? / First time? Use date of birth** toggle so returning users sign in with mobile + PIN (no DOB lockout). Org type is remembered after a successful login and cleared on sign-out. After family PIN is saved, the chooser explains **Student app** (timetable, marks and fees) vs **Guardian view** (what a parent sees). **`users.isfactory = true`** marks a **platform super admin**; login response includes **`isfactory`** and the session stores it for future cross-org tooling (same admin UI as org admin today).

### `/auth/forgot-password`
- **Who:** Public
- **Purpose:** Request a password reset link by email.
- **Rules:** Same success message whether or not the email exists. Rate-limited on server. No role or organization picker.

### `/auth/reset-password`
- **Who:** Public (link from email)
- **Purpose:** Choose a new password after forgot-password.
- **Rules:** Token single-use, ~30 minutes. Password min 8 characters; confirmation must match. Success → sign in.

### `/auth/setup-password`
- **Who:** Public (link from welcome email)
- **Purpose:** Set password for new **admin**, **admin_staff**, and **staff** accounts (and similar email-based users).
- **Rules:** Setup token single-use, ~30 minutes. After the setup email is sent, the account is treated as email-verified so the user can set a password directly (OTP step only if email was not sent). Password min 8 characters. Success → sign in at `/signin`. Org signup at `/register` still sets password during registration.

### `/register`
- **Who:** Public
- **Purpose:** New organization signup.
- **Rules:** Organization type has two choices: **School** and **College**. A new organization is saved as `school` or `college`. If an existing `campusza_user` session is present, it is cleared on open (banner explains who was signed in) so registration cannot keep the old org; after save, `/signin` is shown without dropping into the previous organisation. Choosing type stores org type for in-app screens after login; public `/signin` stays neutral. Placeholders use neutral institution emails/URLs (`admin@yourinstitution.edu`).

---

## Admin — dashboard

### `/admin`
- **Who:** Admin, admin_staff (school); platform super admin (`users.isfactory = true`).
- **Purpose:** School overview for org admins; super admins are sent to the platform registry.
- **Rules:**
  - **School admin:** `GetAdminDashboardPage` — org-scoped overview (see **Dashboard intelligence rules** below). Existing fields preserved: total students/staff, classes today, today’s attendance rate, recent activity. API resolves org from signed-in **email** and stored **organization id**; if stats fail, sign out and sign in again as admin (toast shows the server message).
  - **Super admin (`isfactory`):** Sidebar shows **only** **Registered schools** → **`/admin/platform`**. No other admin nav items. Direct URLs to other `/admin/*` routes redirect to **`/admin/platform`**. Onboarding is skipped. Session stores **`isfactory`** / **`isFactory`**; **`GetSuperAdminFlag`** refreshes the flag on login and admin sidebar load.
  - **Widgets (school admin):** Absent students today; staff on **approved** leave today; upcoming **published** exam sessions; low attendance list; academically weak list (latest **Results Published** series); important notices; count of **Draft** exam mark registers. No fee KPIs on this screen.

### `/admin/platform`
- **Who:** Platform super admin only (`users.isfactory = true` in session).
- **Purpose:** Count and list all registered schools/organizations; configure **Campusza platform fee per active student**.
- **Rules:** Non–super-admins redirect to `/admin`. Data from `GetPlatformDashboardPage`. This is the **only** admin screen super admins may use.
  - **Pricing:** Configured **per organization** (each school row). Choose **per academic year** or **per term** (1st / 2nd / 3rd term, etc.). **Edit pricing** on a row; saved via `SavePlatformStudentPricing` with `organizationid` (`organization_platform_pricing` table).
  - **School list:** **Admin** and **Mobile** come from the org’s primary **admin** user (name from linked staff profile or username; mobile from user `mobile`, else staff phone, else organization phone). **Rate** shows that org’s configured amounts; **Est. platform fee** = active students × yearly rate (or sum of term amounts when billing is per term).

---

## Admin — setup & onboarding

### `/admin/import`
- **Who:** Admin, admin_staff
- **Purpose:** Add many students or staff from Excel or CSV, and download the same list.
- **Rules:**
  - Student columns: name, gender, date of birth (`12-04-2010`), class, section, roll no, admission no, parent name, sign-in mobile, parent email, address. Sign-in mobile is the same number as Add Student. An older "Parent phone" column is still accepted. Staff columns: name, role, subjects, phone, email, joining date.
  - A class written as `1-A`, or class `1` plus section `A`, must already exist for the sidebar year. A missing class is an error on that row. Import never creates a class.
  - Before saving, the screen shows ready rows, rows with a problem (row number and reason), and duplicates. A duplicate is the same admission number, or the same name, date of birth, and sign-in mobile.
  - Save stores only the ready rows, in batches. The user can download the problem rows, fix them, and upload again.
  - An imported student gets a random temporary password. The date of birth is never the password. Nothing is emailed or texted. The password file downloads on this computer.
  - Export uses the same columns as the template.

### `/admin/onboarding`
- **Who:** Admin, admin_staff
- **Nav:** Not in sidebar; forced redirect until complete.
- **Purpose:** First-time school setup (reference values, terms, optional staff).
- **Rules:**
  - Flow order: welcome → **staff** (roles, departments, leave types + optional add staff) → academic structure → teaching setup → grading → **rooms** (at least one room, such as Room 101) → terms → **first class / programme** → finish. A class or section cannot be saved without a room. The Rooms-step room is auto-selected when only one room exists (and defaulted to the first room otherwise). School **Save class** stores the **room id** and links that room to the class. College **Save programme** assigns the chosen room to the section class(es) for the new batch.
  - **Finish** (and Continue after the first class/programme) is blocked until a room exists and the first class/section has a room assigned (not empty / Not set). Toast: school → "Assign a room to the first class"; college → "Assign a room to the first section".
  - Optional lookup categories (e.g. leave types) show **Optional — add later under Settings → References** when empty; required empty categories still say add at least one to continue.
  - Creating the first **school** class also saves every active subject from Teaching setup onto that grade (same data as Period times → **Save grade subjects**) and onto the class, so exam timetables can use those subjects immediately.
  - Finishing setup (and saving the first term) reloads the academic year list and selects the year used for the term, shown as 2026-27. Students and Classes do not ask you to add a year again after a full page reload.
  - Reference chips can be added; suggested/added chips are not shown as removable clutter on wrong steps.
  - Staff roles/departments belong on the staff step, not the grading step.
  - **Terms step:** A school year can hold **Term 1, Term 2, and Term 3** (or more). School onboarding defaults to **1 full-year term (`1 Jun – 31 Mar`)** or lets you pick **1, 2, or 3 terms** and create them together (first term saved **active**, later terms saved **upcoming** so Term 1 stays active). A college year can hold **Semester 1, Semester 2**. Each name is unique in that year. Dates should cover the year and not overlap. The next year can reuse the first term/semester name. Duplicate name + year is blocked. Lists existing terms for the selected year.
  - **Settings → References → Academic terms** lists **every** term (all years). The year column is the term’s academic year. Sidebar year does not hide terms on this screen. Dates show as **1 Jan 2017 – 13 Mar 2017**.
  - A **college** setup says "Set up your college". It suggests departments (Computer Science, Commerce, English, Mathematics), exam types (Internal Assessment 1 and 2, Model Exam, Semester End Exam), and faculty roles (Faculty, HOD, Class advisor). School grades such as LKG and 1–10 are not required and are not offered. The checklist says **First programme and batch** instead of First class. After the programme, batch, and section are saved, Continue is enabled and admin screens stop redirecting to onboarding. Re-saving the same programme code updates that programme instead of saying the course code is already used. **Save programme** shows a spinner while it saves. Register says "Set up your college" after College is chosen, and the student-count list includes "More than 1,000 students".
  - **College** organizations use these same terms as Odd/Even calendar terms. A course semester (Semester 5 of the degree) is not the same as a term.

### College (`/admin/courses`, `/admin/admission-batches`, `/admin/academic-progress`)
- **Who:** Admin, admin_staff, when the organization type is **college** or **university**.
- **School:** These screens and the College sidebar group stay hidden. School classes, grades, terms, attendance, homework, and fees are unchanged.
- **Purpose:** Run several admission batches on one shared academic calendar.
- **Rules:**
  - A course is 3 years (6 semesters) or 4 years (8 semesters). Saving a course creates the semester list and an initial syllabus version. Old syllabus rows are not rewritten when a later version is added.
  - Subjects belong to a course semester, not to a teacher. Each semester lists every subject already used on any course and every subject in **Settings → References → Subject**. Choosing one adds it to that semester. **Add subject** asks for a code and a name, saves it on the semester, and puts it in that shared list so another semester can choose it. A subject already on the semester is not offered again. Each subject on the semester has **Remove**. Remove takes it off that semester only. It stays in the shared list, and adding the same code again puts it back. A teacher assignment for that subject on this semester is cleared with it.
  - An admission batch is one course plus one admission academic year. Several batches can be active in the same sidebar year. The college menu does not show a separate Analytics screen.
  - Semester 1 is mapped to the first academic term of the admission year, then each following course semester uses the next term. Two terms per year (for example Odd and Even) live in **Settings → References → Academic terms**.
  - The running section is a normal class (`BSC-CS · 2021 · Sem 5 · A`) for that sidebar year and term. Attendance, homework, exams, and fees keep using that class.
  - A college setup creates a department, a programme, a batch, semesters, and a section. It does not create a school class such as "B.Sc CS - Year 1-A". Subjects on the semester are copied onto that section. Period times, exams, marks, and fees use the section. Add Student and the marks register list the section only, once a section exists.
  - **Promote** is an admin action while another semester remains. A **confirmation modal** shows exact enrolled student count from the batch, From → To, unpaid fee balance warnings (all years), and unpublished exam mark warnings for active sections before running (Cancel/Promote disabled with spinner while running). If the next semester’s academic term does not exist yet (no linked next term and no active term starting after the current term), **Promote is disabled** with an inline helper and link to create the term (and terms refresh on window focus). **Recent promotions** card lists recent semester/section moves with org-aware wording. Promote completes the current semester, opens the next one, creates the same sections, and moves current students onto the new class. The old **section**, attendance, and marks stay. **Assign faculty** (not teacher) on the Progress panel. Promoting the same semester again does not create a second copy. Each student who moves gets a promotion history row from the old section to the new section.
  - The last semester of the course (semester 6 of a 3-year course, semester 8 of a 4-year course) shows **Complete**. There is no further semester. Complete finishes that semester, marks the batch complete, and closes the students’ current enrollment. After that the row says **Complete** and the button is gone.
  - A student has one profile and one active course admission. Placing them in a section updates the current enrollment and leaves the previous enrollment as history. The student **Overview**, **Attendance**, **Results**, and **History** tabs keep every past semester after promotion. Semester 1 is the admission term, so those students have an enrollment and no promotion yet. Years show by name.
  - A teacher can be assigned to more than one section and subject. The staff profile is not copied.

### `/admin/terms` (redirect)
- **URL:** `/admin/terms` redirects to **`/admin/settings?tab=references&ref=terms`**.
- **Purpose:** Academic terms are created on **Settings → References → Academic terms** (same `terms` table as before).

### `/admin/calendar`
- **Who:** Admin
- **Purpose:** Per-term calendar: closed days, half-days, weekly patterns.
- **URL:** `/admin/school-calendar` redirects to `/admin/calendar`.
- **Rules:** Day types: `open`, `closed`, `half_day`. Exam scheduling blocks closed days and limits half-day end times. Attendance screens show a closed-day or half-day notice for the selected date; marking is still allowed for a special session. The term list shows **every** term, not only the sidebar year, and the year is shown by name (for example Term 1 (2026-2027)). The term that contains today opens first. Sunday closed, Saturday half day, and a dated holiday show on that term.

### `/admin/notifications`
- **Who:** Admin, admin_staff
- **Purpose:** Publish free-text notices and view the same calendar summary staff/students see.
- **Rules:**
  - Resolves the **active term** (today within term dates, else latest active term) and loads that term’s school calendar rules.
  - **Today** shows open / half day / leave (closed) with optional reason from calendar rules.
  - **Upcoming** lists the next non-working days (closed or half day) within three weeks.
  - **Notices:** title (optional), message body, audience (`all`, `staff`, `student`), optional publish from/to dates; soft-delete removes a notice.
  - Staff and students see only notices matching their role and within the publish window.

### `/admin/bell-schedule` (Grade periods)
- **Who:** Admin
- **Purpose:** Bell schedule / period times per grade; grade subjects and staff-by-class.
- **Rules:**
  - Admin picks **academic year** and **term** first. Every bell period row is stored for **organization + academic year + term + grade** (not shared across years or terms).
  - A **school** class of the selected year is listed for every term of that year, so Term 2 and Term 3 can have their own bell times without a second copy of the class. A **college** section stays on its own term.
  - Grade subjects in step 1 are saved per year/term on grade metadata (`subjectIdsByScope`) and mirrored to top-level `subjectIds` so exam eligibility sees them. Scoped and top-level lists are both accepted when checking if a subject is allowed for a grade.
  - **Step 1:** Select subjects for the grade and **Save grade subjects** (stored on grade metadata; synced to all classes in that grade).
  - **Step 2:** After subjects are saved, **Staff by class** shows one card per class; each saved subject has a **Select staff** dropdown (same layout as before). Empty selections are filled automatically from staff who teach that subject (class homeroom preferred when they match); admins can change any dropdown before **Save all classes** or per-class **Save**. Classes are matched to the grade by reference id or name (e.g. UKG stored as id or label on `/admin/classes`).
  - Staff dropdown prefers teachers who have that subject on their staff profile; falls back to all active staff if none match.
  - **Step 3:** Bell times / period quick setup below staff assignment.
  - Periods include teaching slots and break/lunch rows. Admin timetable grid rows follow the bell schedule for the class’s grade, academic year, and term.

### `/admin/class-config`
- **Who:** Admin
- **Nav:** URL only (not in sidebar).
- **Purpose:** Class-level configuration (fees, documents).
- **Rules:** Fee **Assign to students** creates one **`student_fees`** row per current enrollment in that class (`GenerateForClass`); skips duplicate active title+year+term. Config **Archive** is soft delete (`is_active`).

### `/admin/settings`
- **Who:** Admin only. `admin_staff` does not see Settings in the sidebar, and opening `/admin/settings` returns them to `/admin`. Settings page reads and writes (branding, admission series, half-day exam end) require the owner `admin` role.
- **Purpose:** Organization settings and reference values.
- **Rules:**
  - **Notifications** tab explains where messages are sent: in-app notices on `/admin/notifications`, fee reminders on `/admin/fees`, and password/invite email from server mail settings. There are no saved on/off preference switches.
  - **General → Admission Number Series:** configure **prefix**, **next series number**, **suffix**, digit **padding**, and **auto-generate on add**.
  - **General → School information:** load/save org **name**, contact, address from `organizations`; **school logo** via **Upload logo** (`organization_assets`, kind `logo`, stored as **`logo_asset_id`**). Preview uses asset download URL. Max **25 MB**, images only.
  - **Brand color:** click the logo preview (or use the color picker / hex field) to set **`brand_primary_color`** (`#RRGGBB`). Saved with **Save school information**. Drives **primary**, **accent**, gradients, shadows, sidebar, and **student bottom navigation** on all student routes.
  - Preview shows the next admission number (format: prefix + zero-padded number + suffix).
  - When auto-generate is on, admin/staff can leave admission no blank on add student; system assigns and increments the series.
  - **References** tab: sidebar shows **School rooms** (college: **Rooms**), **Academic terms** (college: **Academic semesters**), and lookup lists only (academic year, grade/year-level, section, subject, department, exam types, grade/mark columns, staff/faculty role, leave type)—same set as onboarding. System/status lookups (gender, fee status, report type, payment mode, etc.) are not listed here even if they exist in the database. Reference rows for `room_number` and `term_status` stay hidden. **Add record** applies to the selected lookup category. Each new lookup, including an academic year, is saved with the signed-in **organization id**. Lists load by that id, so a year created for this school or college always appears, and another organization's year does not.
  - Saving a term/semester as **Active** demotes other Active terms to completed so only one shows Active.
  - **Academic structure** tab: choose an **academic year** (from References → Academic year). A **school** year lists its terms (Term 1, Term 2, Term 3) and the year’s classes once. Those classes are used in every term; calendar, exams, fees, and bell times are saved for the term you pick. A **college** year still groups each section under its term. College sections with no term appear in a warning block. Student counts use the same live enrollment totals as **Admin → Classes** (`count / capacity`). Links to manage terms and `/admin/classes`. URL: `/admin/settings?tab=academic-structure&year={referenceId}`.

---

## Admin — people & classes

### `/admin/students`, `/admin/students/:id/:tab`
- **Who:** Admin
- **Purpose:** Student roster and profile (enrollment, history).
- **Rules:**
  - The student list shows grey placeholders until the year and the rows have loaded. It does not say "No students" or show a zero count before that.
  - The student list shows grey placeholders until the year and the rows have loaded. It does not say "No students" or show a zero count before that.
  - Typed values stay when you change tabs. Closing the form with unsaved edits asks "You have unsaved changes". If a required field is on another tab, the message names that tab and opens it (for example "Add a guardian on the Parents tab"). After a successful save, a green **Saved** stays next to the button.
  - **Edit** opens `/admin/students/{studentId}/{tab}` (bookmarkable tabs: `overview`, `basic`, `academic`, `parents`, `address`, `medical`, `transport`, `fees`, `attendance`, `results`, `documents`, `history`). Clicking a student from `/admin/students` and `/admin/students/{id}` both open **`…/overview`** by default. **Overview** groups records by **enrollment (year + semester/class)** newest first (matching attendance, exam marks, fees, and promotions per placement, with normalized year fallback for orphan rows so UUIDs never duplicate cards and college semesters stay distinct). Empty attendance on Overview says **No attendance yet**. **Attendance**, **Results**, and **Fees** bypass the sidebar academic year filter (`listallyears`) so prior-year day marks, exam rows, and fee balances remain visible after promotion even when viewing another year in the sidebar. Current enrollment lookup also bypasses the sidebar year filter. **Fees** and **Documents** have **no year/term picker** on edit — **all** ledger rows and document statuses load for that student (fees show year, term, class/section, **Balance** = amount − paid, due date); **Add fee** / **From class/section template** use **current enrollment** only; **Mark paid** / **Record payment** on a row sets `paid_amount` (status auto: paid / partial / unpaid / overdue). Basic **Date of Birth** on Add Student, Edit Student, Staff Students, and student Sign-in uses a masked **`dd/mm/yyyy`** input with matching `(dd/mm/yyyy)` hint (validated strictly as calendar date via `parseIndiaDob`). Academic **Section** resolves reference names and falls back to the class-name suffix when raw section is blank; Academic **Year** resolves reference names. College Academic tip links **Next semester** (`/admin/academic-progress`). College wording uses Section / Previous Institution labels and hides school-only Transfer text. **History** is read-only enrollments, transfers, promotions (college copy uses section/semester wording). **Back to students** returns to the list.
  - Enrollment is per academic year; history is not overwritten on promotion.
  - Add student requires first name, last name, sign-in mobile, date of birth, class, and academic year. Empty required fields are marked. Sign-in uses that mobile, not the parent phone. The signed-in person's email is never written into the student's email, phone, or parent email.
  - A college student list always opens, even when there is no school grade. Add Student asks for the programme, batch, and section (for example BSC-CS · 2026-29 · Sem 1 · A).
  - Student save and import never show raw database errors. A semester check failure says "Couldn't save this student. Check the section and semester." Empty semester type is stored as unset, not an empty string.
  - Roster **class / year** column reflects the student’s **current enrollment**, resolved from the linked **class** record (not stale copied names on the enrollment row alone).
  - Single **roster** view with year/class filters (no Fees / promotion / transfer tabs on this page — use **`/admin/fees`**, **`/admin/promotion`**, and student **History** tab).
  - The list is **50 students at a time** for the sidebar academic year (server `academicyear` filter). Changing the sidebar year **resets the class filter and refetches immediately**. A page-local **This year / All years** toggle passes `listallyears` to list current enrollments across all years (and exposes all classes/sections in the class filter) without clearing the sidebar year. Search by name, student number, or class runs on the server. **Previous** and **Next** move the page. The count is everyone who matches, including students on other pages. Address, medical notes, and photo stay on the open student.
  - Saving the student **profile** does not change class or academic year; placement updates only through enrollment APIs (promote / transfer / **re-admission**).
  - **Parents** tab stores father, mother, and guardian contact details. Below that, **Parent portal access** creates or links a legacy parent email account for multi-child sign-in. The default family login remains the student mobile.
  - Search on the roster also lists matching **former students** (`transferred` or `inactive`) so they can be opened after they leave the current-enrollment list.
  - **Re-admission:** On Overview, a student with status **transferred** or **inactive** and no current enrollment can be re-admitted into a class. This calls `POST …/StudentEnrollment/ReEnrollStudent` and reuses the same student id and admission number. Opening that student by id still works after they left school.

### `/admin/fees`
- **Who:** Admin, admin_staff
- **Purpose:** Organization-wide **student_fees** ledger (read, filter, create).
- **Rules:**
  - **Academic year** comes from the admin sidebar (no year picker on this page). Filter by **term** and **class**; search student/title/class. **Class** list appears after **academic year** is chosen (narrowed further when a term is chosen).
  - The ledger shows **50 fee rows at a time**. Search runs on the server. **Pending** is the total for the filtered year, term, class, and search, including rows on other pages. Opening one student still loads that student's own fees.
  - **Add fee** button opens one unified dialog with two modes: **Whole class (fee plan)** (one-time via `GenerateForClass`, or recurring monthly/quarterly/term/yearly plan saved & assigned to the class/section in one step) and **One-off for selected students** (multi-select student checkboxes with `Save` per selected student). **Academic year** comes from the sidebar; term, class/section, and optional template from class config update scope live.
  - For a **school**, the year’s classes stay available when Term 1, Term 2, or Term 3 is chosen. The fee row stores the term you picked. A **college** section is offered only for its own term.
  - Below the ledger table, **FeeDesk** keeps **Concession** (save sibling / staff child / scholarship concession before assigning a whole-class fee plan above), **Who still has to pay** (dues & Excel/reminder), and **Money collected** (daily collection report).
  - The ledger table shows **Amount**, **Paid**, and **Balance** (`total − paid`).
  - A concession (sibling, staff child, scholarship, or other) needs a reason and is taken off before the plan is assigned.
  - **Record payment** is on the Fees list and on the student Fees tab. The form shows the student name, fee title, and balance. The date starts as today, written as 18/11/2026. After saving, the form becomes the receipt (receipt no., amount, balance) with **Print receipt** and **Done**. **Save payment** is hidden so it cannot be clicked twice. A smaller amount is a partial payment.
  - A receipt has a running number, the school name, the student, class, **roll number** (looked up from enrollment), parent, the fee, the amount in figures and words, the payment, and the **cashier's display name** (resolved from staff or user). Print A4 or A5. **Download** produces a real PDF file (not HTML). Reprint the same receipt. Cancel it with a reason. A cancelled receipt stays cancelled and is not edited.
  - The due date is saved as the calendar day you pick.
  - No archive on this screen (read-only ledger aside from **Add fee** and **Record payment**). Archive remains under **Students → Edit → Fees**.

### `/admin/promotion`
- **Who:** Admin, admin_staff
- **Purpose:** **Promote** (bulk, new year/class) and **Transfer** (one student, same year, new class). Loads students across all academic years (`listallyears`) regardless of sidebar year. **From academic year** and **To academic year** are dropdowns of existing years (synced when **From class** changes). **To class** includes an **Add** footer (grade + section); terms refresh on target-year change, on window focus, and immediately inside **Add class** before reporting missing terms. If there is **no term** for that year, Add class stays disabled with a link to Settings → Academic terms (not only a toast). Class create still requires an **active term**; full class setup stays on **Classes**.
- **Data rule:** PostgreSQL enforces **at most one** `student_enrollments` row with `is_current = true` per `(organization_id, student_id)` (partial unique index). Historical rows stay `is_current = false`.
- **Rules:**
  - **Confirm before promote:** Modal shows student count, From → To, and warns when selected students have unpaid fee balances or unpublished exam marks. Cancel/Promote stay disabled with a spinner while promoting.
  - Promotion candidate checkboxes default to **selected**.
  - **Recent promotions** card lists date, `fromYear fromClass → toYear toClass` (for example `2026-2027 1-A → 2027-2028 2-A`), student count, and a link to view students.
  - **Promote:** Pick **From class** to load current enrollments (matches class id, or same class name + academic year when duplicate class rows exist). Section labels may be reference ids or names — both are accepted.
  - **Source match:** Bulk promote only closes a row that is still **current** and matches **organization**, **source class**, **source academic year** (reference id or display name), and **from section** when provided (empty = whole class).
  - **Promote and repeat:** New enrollment **academic year** always comes from the selected **To academic year** (resolved via reference values), with class row year as fallback only if the request omits a resolvable label.
  - **Repeat:** Same student id and admission number; new enrollment in the **to** academic year, usually the same class placement as the closed row.
  - **In-school transfer** (`TransferStudent`, Transfer tab): Same `students.id` and admission number. Close prior current enrollment, create one new current enrollment, sync placement pointer, write `student_transfers`. Student stays **`is_active`**. This is **not** bulk promote **transfer out**.
  - **Transfer out of school** (bulk promote outcome `transfer_out`): Close current enrollment only (no new current enrollment). Clear placement pointers on `students` (`current_semester_type` set to **NULL**, not empty). Set `students.status` to **`transferred`**, keep **`is_active = true`** for future re-admission. Writes `student_promotions` / academic history only — **no** `student_transfers` row. Promotion history stores **NULL** target class ids when there is no destination (not empty strings).
  - **Left school** (bulk promote outcome `left_school`): Close current enrollment only. Clear placement pointers. Set **`is_active = false`** and `students.status` to **`inactive`**. Historical enrollments, exams, and academic history remain.
  - If no active enrollment matches the source class, promotion **fails** with an error (no silent no-op).
  - History visible on `/admin/students/:id` (Promotions / Transfers tabs).

### Student lifecycle (implemented behavior)
- **Admission:** `CreateStudentWithEnrollment` creates `students` + one **current** enrollment; syncs placement pointer.
- **Promote / repeat:** Bulk `PromoteStudents` closes matched **current** row, optionally creates new current enrollment (promote/repeat only).
- **In-school transfer:** `TransferStudent` closes current row, creates new current enrollment, writes `student_transfers` (not bulk transfer out).
- **Transfer out / left school:** Close current only; clear placement; status **`transferred`** (out) or **`inactive`** (left); **zero** current enrollments.
- **Re-admission:** `ReEnrollStudent` on eligible status, no current row; reuses **`students.id`** and admission number.
- **Integrity:** At most one `is_current = true` per student per org (partial unique index + transactional workflow).
- **Automated checks:** PostgreSQL integration suite tagged **`Lifecycle`** (`StudentLifecycleEndToEndIntegrationTests`) uses `LC6-` prefixed data and cleans up after each run. Requires `CAMPUSZA_INTEGRATION_POSTGRES` or dev `appsettings` connection.

### Enrollment tenant isolation (Phase 5)
- **Organization:** All enrollment, promotion, transfer, and academic-history APIs resolve **organization from authenticated session** (`RequireTrustedAsync`). Client-supplied organization id must match session or signed-in email; it is **not** accepted alone.
- **Reads:** Enrollment and history queries always filter `organization_id`. Parent role may read enrollment/promotion/history only for **actively linked** students. Students may read only **their own** profile-linked id.
- **Writes:** Mutations verify student, enrollment, and class belong to the resolved org. Lifecycle changes run in a **single DB transaction** with per-student **`pg_advisory_xact_lock`** (promote, transfer, re-admission) plus the **one-current-enrollment** unique index.
- **Direct insert:** Public `StudentEnrollmentService.Insert` is **blocked**; use admission / promote / transfer / re-enroll APIs only.

### Re-admission (`ReEnrollStudent` API)
- **Who:** Admin, admin_staff (same org as student; via enrollment API).
- **Purpose:** Bring back a student who **transferred out** or **left school** without creating a new permanent identity.
- **Rules:**
  - Reuses existing **`students.id`** and **admission number** (`student_id`); system does not assign a new admission number.
  - Student must belong to the requesting **organization**.
  - Student must have **no** current `student_enrollments` row (`is_current = true`).
  - Eligible lifecycle status only: **`transferred`** (transfer out) or **`inactive`** (left school).
  - On success: set **`students.status`** to **`active`**, **`is_active = true`**, create one new **current** enrollment (year, class, section, roll), sync placement pointer, preserve all prior enrollment and academic history.
  - **Rejected** if the student already has a current enrollment or is not in an eligible status.
  - Audit: new enrollment **`created_by` / `created_at`**; **`student_promotions`** row with existing type **`promoted`** and notes prefixed **Re-admission** (no new promotion_type). Optional **`reenrolledby`** and notes on the request.
  - Entire operation is **transactional** (rolls back on failure; respects one-current-enrollment index).
  - UI: Admin Students search → open the former student → **Overview** → **Re-admit student**.

### `/admin/staff`
- **Who:** Admin
- **Purpose:** Staff roster, subjects, roles, departments. College labels say **Faculty**.
- **Rules:**
  - Staff must have **subjects** on profile for timetable and **replacement** matching.
  - **Add Staff** / **Add Faculty** opens `/admin/staff/new` (full screen). Role options merge hardcoded roles with **Settings → References → Staff role** (college: Faculty / HOD / Section advisor).
  - **Edit** on a card turns that card into an inline form (same fields as create/edit). **Save** / **Cancel** on the card; only one card can be edited at a time.
  - Each roster card shows First Name, Last Name, Email, Phone, Role, Department, Subjects, and Status. **Edit** and **Delete** are on the card (no view-profile action). Staff cards use a **flat** layout (no drop shadow) with a slightly darker border. Search is inline below the page title (no outer card/border).
  - Remove uses a confirmation dialog.
  - Create and edit require first name, last name, email, department, and role. If department is not selected, **Save** is blocked and an inline error is shown under the department field (and a toast). Subjects are optional. Status is edited only on the edit screen / inline card. College email placeholder uses the college domain hint.
  - After save, the screen returns to the roster. A new person is **Not invited** until someone clicks **Invite to app**.
  - **Invite to app** on a staff card and on Add Staff emails a set-password link. If SMTP email is turned off or delivery fails on the server, it still opens the user challenge, marks the admin-invited email verified, and shows a **Share password setup link** modal with a copyable one-time `/auth/setup-password?token=...` link so teachers can set a password and sign in. On `/signin`, if email is turned off for a `setup_required` account, the page prompts the teacher to ask their admin for that setup link. After the person sets a password, the card says **Active**. **Resend invite** sends/regenerates the link again.
  - The sign-in page tells teachers to use the invite email their school sent.

### `/admin/staff/new`
- **Who:** Admin
- **Nav:** URL only (opened from **Add Staff** on `/admin/staff`).
- **Purpose:** Create a staff member.
- **Rules:** Same required fields as the staff roster create rule above.

### `/admin/staff/:id/edit`
- **Who:** Admin
- **Nav:** URL only (optional deep link; roster **Edit** uses inline card edit instead).
- **Purpose:** Update one staff member on a dedicated screen.
- **Rules:** Same fields as inline edit. Missing id shows “not found” and back to roster.

### `/admin/classes`
- **Who:** Admin
- **Purpose:** Classes, sections, academic year, term assignment.
- **Rules:**
  - **Class homeroom:** Each **active class** may use a given **school room** at most once per **academic year** (e.g. Room 1 for LKG-A in 2025–26 blocks another class in **that same year**; the same room may be reused for a new year’s classes). Timetable and exams may still use the same room in other periods; this rule applies to the class **Room** field on `/admin/classes` only.
  - **Room picker:** Homeroom choices come from **Settings → References → School rooms**. The room dropdown on add and edit always ends with **Add room**. Clicking it opens a name and capacity form in that same list, saves the room, and selects it.
  - **Staff picker:** Class mentor and assistant mentor dropdowns on add and edit always end with **Add staff**. Clicking it closes the list and opens the form under that field: first name, last name, email, department, and role. Every field can be clicked. Save creates the staff member, selects them, and sends the same password-setup email as **Staff**.
  - **Year, term, grade, and section pickers:** Academic year, grade, and section dropdowns end with **Add** and ask for a name. Term asks for a name plus start and end dates, and uses the year already chosen on the form. A name that already exists for that list is selected instead of saved again. Term dates must not end before they start. The same add action is on the edit card for academic year and term.
  - Term dropdown filters by **selected academic year** (term’s `academicyear` / name must match).
  - Empty term list usually means term is tied to a different year label (e.g. 2026–2028 vs 2026–2027).
  - **Class cards** follow the **sidebar academic year**. A section from an earlier year stays on that year's list and appears when that year is selected. The timetable uses the same year.
  - **School terms:** Create the class once for the year. Do not copy it for Term 1, Term 2, and Term 3. Those terms are periods inside the year.
  - **Class cards** list the same summary fields as edit: academic year, term, subject, teacher, room, student count, schedule, class mentor, assistant mentor (empty assistant shows **No Assistant Mentor**).
  - **Student count:** `GetAdminClassesPage` counts distinct students per class from active and historical enrollments (with `0` fallback when current enrollments are empty, avoiding stale `classes.current_enrollment`). Current enrollments show as `N students`; when current is **0** and past enrollments exist (e.g. after promote), cards on Classes and **Settings → Academic structure** show **`N student(s) completed`** / **`N completed`**.
  - Card actions: **Edit** (inline on card, Save/Cancel) and **Delete** icon buttons; one class editable at a time (no edit dialog).
  - Roster cards are **compact** in view mode (summary line + short grid); editing expands one **full-width** row for the form (from `sm` breakpoint up; single column on small phones).

---

## Admin — timetable, leave & substitutes

### `/admin/schedule`
- **Who:** Admin
- **Purpose:** Class timetables, leave, substitute teachers.
- **Rules:**
  - **Classes on the timetable** are the same set as `/admin/classes` for the **sidebar academic year**. Earlier college semesters appear when that year is selected.
  - **Week navigator:** Column headers show **day + date** (en-GB) for the selected week.
  - **Timetable cells:** Weekly template; **substitutions** show per **date** (yellow ring + “Sub” + substitute name on that weekday’s date).
  - **Leave:** The signed-in email identifies who is saving. An admin records leave for the staff member they choose. A staff member’s own request is saved on their staff profile. Cannot record overlapping **pending/approved** leave for the same staff and overlapping dates.
  - **Leave duration:** Replacement needed only on **actual leave days** in range, not whole week.
  - **Assign replacement:** (1) Pick **free teacher** at slot, (2) Pick **subject** from that teacher’s profile (default = scheduled subject if they teach it).
  - After assign: card removed from “needs replacement”; entry appears in **Replacement history**.
  - Replacement stores `subject_id` / `subject` (migration: `add_staff_replacement_subject.sql`).
  - **Auto-generate:** Opens with **no** grades/classes pre-selected. After you check a grade (e.g. UKG), the **Classes** list shows only classes for that grade (matched by grade id or name). Pick classes, then **Generate** (disabled until at least one class is checked).
  - **Class View tab:** Search or pick a class; cards show grade/section, class teacher, periods/week, working days, subjects, and teachers; **View Schedule** shows that class’s weekly grid (read-only; uses that grade’s bell schedule).
  - **Add Schedule** always includes a **Class** field. Teacher options show the name only when they have no subjects (no trailing dash).
  - **Staff View tab:** No default “all staff”; pick a staff member (or **View Schedule** on a card) to see their weekly grid. The Subjects line is hidden when the staff profile has no subjects.
  - **Subject/week summary:** Per-class table shows periods per subject per week on the Timetable tab.
  - **Rooms:** Period room choices come from **Settings → References → School rooms** (`SchoolRoom/Select`), shown by name (e.g. Room 101) even when a class stores the room UUID. Saved timetable rows store the room **`school_rooms.id`** in `staff_schedules.room`. Room double-booking is blocked when the same room id overlaps on the same day and time (frontend validation + backend on save).

### `/admin/attendance`
- **Who:** Admin
- **Purpose:** View/manage attendance across school.
- **Rules:** **Academic year** from admin sidebar is sent as `academicyear` on attendance **Select**. The server uses that id (and the matching year name) to return **current students** enrolled in that year and **staff** linked to classes in that year, including people with no mark yet. Class filter lists classes for that year only. Dates formatted consistently (en-GB). The selected date shows a closed-day or half-day notice from `/admin/calendar`. Past-day lock uses the organisation local date. The daily register still stores each day for one class and one date. Marking, changing, or clearing a student's day updates that student's saved total (days marked, and days present including late).
  - **This Week's Attendance** uses Mon–Sun (Asia/Kolkata calendar dates) via one date-range attendance select scoped by academic year (class filter on the client). The daily register still uses the single-day roster path. **Mark All Present** merges saved records by person without clearing other classes/sections on the same date, updates the matching day bar immediately, reconciles with the server, and reports save failures.

### `/admin/homework`
- **Who:** Admin
- **Purpose:** Overview of homework assignments.

### `/admin/exams`
- **Who:** Admin / admin_staff
- **Purpose:** Create **exam series** (term, date range, assessment type) and open **grade timetable** for subject dates.
- **Rules:**
  - **List layout:** **Cards** (default) or **List** table toggle on the series list; search filters by name, term, type, and status. Choice is remembered for the browser session.
  - **Save details** on edit keeps you on the list; **Edit grade timetable** / **Save & open timetable** opens `/admin/exams/:seriesId` for subject dates. Create flow still opens timetable after save.
  - Series save validates an explicit assessment type (`Pick an assessment type` if left blank or on the `"From reference values (assessment)"` placeholder, and auto-selects the first real assessment type when available) **before** tenant/DB queries; both Axios (`20s` timeout) and PostgreSQL connection retries (`12s` connect, 2 retries × 400ms) fail fast, show a spinner while disabling controls, and always display server/network error toasts.
  - Series dates must fall within the selected **term**; academic year must match the term. The create/edit dialog shows the selected term's date range directly under the date inputs, constrains the date pickers (`min`/`max`) to that term, and shows **`No term covers these dates. Add a term`** linking to **Settings → Academic terms** when no term covers the chosen dates.
  - The **Term** dropdown on create and edit shows the term with its year, for example **Term 1 (2026-2027)**.
  - Lifecycle: **Draft → Scheduled → Published** (Cancel allowed with reason). **Validate** runs calendar, overlap, and session checks before publishing.
  - **Publish exam dates** is the primary Exams action: from Draft with sessions it schedules then publishes; from Scheduled it publishes. Greyed out until at least one session exists (tooltip explains why). Save and publish show a spinner and stay disabled until the request settles. **Publish results** on Marks publishes series results after registers are approved.
  - Publishing exam dates sets all non-cancelled sessions in the series to **Published** (students only see published series + published sessions).
  - Sessions support **multiple classes** on one sitting (combined exam).
  - Subject must be allowed for each attached class (grade metadata + class subjects). College gaps link to `/admin/courses`.
  - **Publish exam dates** stays available on the series list while status is **Scheduled**. Session editing is allowed only while the series is Draft or Scheduled.
  - **School calendar:** `closed` days block exams; **half_day** allows exams only until the configured latest end time (`organizations.settings` → `{ "exams": { "halfDayLatestEnd": "12:00:00" } }`, default `12:00:00`). Policy text is returned on `GetAdminExamsPage` for admins.
  - **Student overlap:** saving or validating detects the same student (current enrollments across attached classes) with overlapping exam times on the same date.
  - Organization scope enforced server-side (`OrganizationIdResolver`); do not trust client org IDs alone.

### `/admin/exams/:seriesId`
- **Who:** Admin / admin_staff
- **Purpose:** Timetable for subject exam dates — by **grade** (school) or by **section** (college).
- **Rules:**
  - Saving a series from `/admin/exams` always opens this page. A **school** picks **grade**, enters **exam date** per subject, and saves for all sections of that grade. A **college** picks a **Section** (e.g. BSC-CS · 2026-29 · Sem 1 · A); the grade dropdown is replaced with that section list and wording uses Section instead of Grade.
  - **Publish exam dates** is also available on this detail page (same schedule-then-publish flow as the list, with busy state).
  - Default start/end at the top fill new rows; each subject row has its own **Start** and **End** for multiple papers on one day (e.g. morning 9–12, evening 4–6). Quick slot buttons set all rows; adjust individual subjects as needed.
  - **All sessions** lists saved rows with display dates (e.g. 21 Nov 2026); **Edit in planner** selects that grade/section in the planner above. Session **Max** / **Pass** marks are editable per subject (defaults follow exam type, e.g. Internal = 25).
  - Labels follow org type: Class→Section, Grade→Semester/Section, etc.
  - Combined exams: one save attaches every class section for the selected grade. No separate single-subject form.
  - **Seating** link opens room allocation for a session.
  - Session save/validate uses same calendar, overlap, and subject rules as series-level validation.
  - If a subject is missing from the grade, the timetable shows an inline note such as **English isn't added to Grade 1 yet — Add it now** (saves that subject onto the grade and its classes) instead of only a red error. In college mode, the planner only lists subjects linked to the selected section/semester and shows an inline link to Courses / Sections when none are linked.

### `/admin/rooms` (redirect)
- **URL:** `/admin/rooms` and `/admin/exam-rooms` redirect to **`/admin/settings?tab=references&ref=rooms`**.
- **Purpose:** **School rooms** master — class homeroom, timetable, exam seating — managed on **Settings → References → School rooms**.
- **Rules:** One pool of rooms for the whole school. Unique active name per org; positive capacity; optional seating grid (rows × columns must not exceed capacity). Cross-org room references rejected on class/timetable/exam save. **`room_number` reference values are deprecated.**

### `/admin/exam-rooms`
- **Purpose:** Alias redirect to **Settings → References → School rooms** (same as `/admin/rooms`).

### `/admin/exams/:seriesId/sessions/:sessionId/seating`
- **Who:** Admin / admin_staff
- **Purpose:** Assign rooms to a session, generate seats (`RollNumber` / `AdmissionNumber`), view seat plan; invigilator API available.
- **Rules:** Rooms must not overlap other sessions at the same date/time; allocated capacity ≤ room capacity; total capacity must cover eligible students before seating; manual/locked seats preserved on auto-generate; published sessions require correction reason; `FOR UPDATE` session lock during seating writes.
  - Header shows **subject · date · time**. School subjects use reference names; college subjects resolve from the session class subject list (not raw UUID).
  - **Manual assign:** Student must belong to a class on the session; room must be allocated to the session; replacing an occupied or locked seat requires explicit replace and/or correction reason.
  - **Invigilators:** Staff assigned per session room; staff and room must belong to the organization.

### `/admin/exam-marks`
- **Who:** Admin / admin_staff
- **Purpose:** Class-/section-wide **exam marks register** (one row per student, column per subject session); approve registers and publish **Results Published** for the series. UI labels follow org terminology (Class vs Section).
- **Rules:**
  - Header shows **Register — &lt;Subject&gt;, &lt;Class/Section&gt;** (subject names, not UUIDs; college resolves course subjects via class subject list when needed).
  - Registers are keyed by **exam series + class**; combined sessions (e.g. 10-A + 10-B Maths) use the **same** `exam_session_id` but **separate** registers per class roster.
  - **Access:** `GetRegister` treats `users.role` **admin** / **admin_staff** as full register access (no staff row required). Staff users need a matching **staff** profile (by `profile_id` or staff email).
  - Workflow on `exam_class_mark_registers`: **Draft → Submitted → Approved**; reopen requires reason and audit; approved registers block edits until reopen.
  - **Submit marks** is available to staff and admin while the register is Draft. **Approve** appears for admin when Submitted. Series dropdown labels use **Dates published** vs **Results published** (never a bare “Published”).
  - Owner **Publish results** auto-approves complete submitted/draft registers for that series so publish is not blocked when the owner enters marks themselves. Errors name the **class + section**, never a raw register GUID.
  - Marks: `Present` within `max_marks`; **Absent / Excused / Exempt ⇒ NULL marks**; **Pending + NULL** = not entered (distinct from zero).
  - Score box stays enabled while status is Pending or Present; typing a score sets status to **Present** (hint: “Enter a score to mark Present”). Absent / Excused / Exempt still clear and block the score.
  - **Staff save:** class mentor / assistant mentor may edit **any subject column** on that class register; timetable teachers may edit columns for subjects they teach on `staff_schedules`; others may edit if the subject is on their staff profile. (Exam sessions are already limited to the selected class.)
  - `exam_marks` is separate from legacy **`/staff/grades`** (`student_grades`); no sync between them.
  - Print-friendly register view via browser print CSS.

### `/admin/approvals`
- **Who:** Admin / admin_staff
- **Purpose:** List submitted class mark registers and **Approve** them (or open the marks page).
- **Rules:** Empty state when nothing is waiting. Approve uses the same rules as Marks (complete attendance/scores). Linked from the Exams sidebar group.

### `/staff/exam-marks`
- **Who:** Staff (class teacher, scheduled subject teacher, or subject on profile for that class)
- **Purpose:** Enter and submit class exam marks for assigned classes/subjects only.
- **Rules:** Same register grid as admin; cannot approve or publish; invigilator assignment does **not** grant marks entry. Class list includes mentor classes and classes from the staff timetable.

### `/student/exam-results`
- **Who:** Student
- **Purpose:** View **own** results after series status **Results Published**.
- **Rules:** API rejects other students’ IDs and unpublished series; totals exclude exempt subjects; absent rows do not invent marks.

### `/admin/reports`
- **Who:** Admin, admin_staff
- **Purpose:** Download the organization’s records as Excel.
- **Rules:**
  - A **school** lists each academic year. **Download Excel** saves that year: students, classes, fees, attendance (days marked and days present), homework, and published results.
  - A **college** lists each batch, labeled like **BSC-CS · 2024–2027**. **Download Excel** is available only when that course is **complete**. The file covers the whole duration: students, semesters, fees, and published results. A course that is still running says so, and the button stays off.

### `/admin/profile`
- **Who:** Admin
- **Purpose:** User profile; sidebar name from session email/username.

---

## Staff

### `/staff` — Dashboard
- **Who:** Staff
- **Purpose:** Today’s schedule plus **pending work**: attendance completion, homework follow-up, draft marks entry, students needing attention, leave status.
- **Rules:**
  - **Attendance marked** = classes with a timetable today where **every** currently enrolled student has a saved attendance row for org-local today (same rule as `/staff/classes` attendance).
  - **Attendance pending** lists classes not yet complete; links to `/staff/classes?classId=&tab=attendance`.
  - **Homework follow-up due** — active assignments with due date on or before today (or no due date and assigned ≥ 7 days ago); status `assigned`. UI label **Homework follow-up due** (not submission review).
  - **Marks entry pending** — `exam_class_mark_registers.marks_status = Draft` only (**Submitted** = awaiting admin approval, not teacher entry).
  - **Students needing attention** — union of shared low-attendance and academic-risk rules, scoped to staff assigned classes.
  - **Apply for leave** — staff may submit **pending** leave only (`StaffLeave/Save`); server forces own staff id and blocks approve/reject for non-admins.

### `/staff/classes`
- **Who:** Staff
- **Purpose:** **Hub for class work** — pick a class, shared date, then **Attendance** or **Homework** tab.
- **Rules:**
  - Left panel = class list; right panel = tabs (**Attendance** | **Homework**) for the **active class**.
  - One **date** control applies to both tabs (today shortcut available).
  - URL: `?classId=` and `?tab=attendance|homework` (Homework nav links to `?tab=homework`).
  - Attendance: mark present/absent/late per student; past dates read-only. A closed-day or half-day notice appears when the selected date is not a full school day.
  - Homework: add/edit/delete for **selected class** on selected date (timetable slot or class fallback).

### `/staff/attendance`
- **Who:** Staff
- **Nav:** URL only; primary flow is **Classes & attendance** (`/staff/classes`).
- **Purpose:** Dedicated attendance view (class + date).

### `/staff/schedule`
- **Who:** Staff
- **Purpose:** Personal timetable with **date** overrides (leave & substitutes).
- **Rules:**
  - Date picker selects **effective** day (not only weekly template).
  - **Substitute duty** (`substitute`): staff covers another teacher — marked **Substitute** (amber), “covering for …”.
  - **Covered** (`covered`): own class while on leave — **Substitute** badge + replacement name.
  - **On leave** (`on_leave`): approved leave, awaiting or showing substitute.
  - Weekly grid highlights selected day column; substitute cells show **SUB** tag.
  - Requires `staff_replacements.subject_id` columns in DB (see migrations).

### `/staff/homework`
- **Who:** Staff
- **Nav:** Redirects to `/staff/classes?tab=homework` (homework lives on Classes page).
- **Purpose:** Legacy route; use Classes page homework tab.

### `/staff/students`, `/staff/students/:studentId`
- **Who:** Staff
- **Purpose:** Read-only **class roster hub** — pick an assigned class, search students by name or admission number, export CSV, and open **View profile** (`/staff/students/:studentId`).
- **Rules:**
  - Left panel = assigned classes with student count; right panel = roster for **active class**.
  - Zero-class empty state says `"You have no classes yet. Your admin needs to assign you."`
  - Teachers cannot add, edit, import CSV, transfer, or promote students from `/staff/students`, and personal student login phone numbers are hidden from teacher student tables/profiles (admin screens retain full management).

### `/staff/notifications`
- **Who:** Staff
- **Purpose:** View school calendar today + upcoming closed/half days, admin notices (`all` + `staff`), and **post/delete class notices** for assigned classes (`student` audience scoped to `class_id`).

### `/staff/grades`
- **Who:** Staff
- **Nav:** URL only (not in sidebar).
- **Purpose:** Grades per class/term; assessment components and weights.
- **Rules:** Component codes locked after first save if grades exist.

### `/staff/documents`, `/staff/documents/:documentId/students`
- **Who:** Staff
- **Nav:** URL only (not in sidebar).
- **Purpose:** Document requirements and per-student status.

### `/staff/profile`
- **Who:** Staff
- **Purpose:** Update staff name, phone, and photo (without re-entering password), plus email and password (`User/UpdateProfile`).

---

## Student

**Portal status:** Student login via `/signin` → **Student** tab (mobile + DOB). Sidebar/bottom nav routes below.

**Shell branding:** On all student screens (mobile top bar and lg+ sidebar), the app shows the **school name** and **school logo** from organization settings (`logo_asset_id` or legacy `logo_url`), not the Campusza product mark. If the org has no name configured, the Campusza fallback is shown until branding loads or when name is missing. When **`brand_primary_color`** is set, student UI uses it as the primary theme color.

### `/signin` (Student & parent)
- **Who:** Student and guardians (same credentials)
- **Rules:** Mobile number + date of birth the first time. API: `User/LoginWithMobile`. If that sign-in still used the date of birth, or the password was temporary, the next screen asks for a 4 to 6 digit PIN, a password, or a text code. The date of birth is not accepted again after that. Text codes are not sent while messaging is off. After the new secret is saved, they choose **Student app** (timetable, marks and fees) or **Guardian view** (what a parent sees). **Staff** tab remains email + password.

### `/student` (learning dashboard)
- **Who:** Student (signed in with mobile + DOB)
- **Nav:** **Home** (bottom nav + lg sidebar)
- **Purpose:** Mobile-first **Student Learning Dashboard** — daily classes, homework follow-up, attendance, published results, notices, calendar highlights.
- **Rules:**
  - Single API: **`GetStudentDashboardPage`** (`email` + org from session; **`studentid`** must match user **`profile_id`** or is ignored server-side).
  - **Attendance %** uses **`DashboardAttendanceRiskRules`** from enrollment join/admission date through org-local today (same formula as admin/parent dashboards; not a separate metric).
  - **Homework pending** uses **`DashboardInsightService.GetHomeworkFollowUpCountAsync`** for the student’s current class; list shows assigned titles and due dates only (**no submission status** — submission workflow not in app).
  - **Results** only from exam series in **Results Published** status via **`GetStudentResults`**.
  - **Timetable** slice from **`GetStudentTimetablePage`** for org-local today (period, subject, teacher, room, slot status).
  - **Notices** count = up to 5 visible **`student` + `all`** notices (not unread/read tracking).
  - **Calendar events** = upcoming non-open **day overrides** from the notifications/calendar bundle (next 45 days).
  - Widgets link to existing routes (`/student/timetable`, `/student/homework`, `/student/exam-results`, `/student/exams`, `/student/fees`, `/student/notifications`, `/student/profile`).
  - **Unavailable on dashboard:** letter grades (not in results API), unread notification badges, homework submission state, achievements/certificates (P2).

### `/student/homework`
- **Who:** Student (signed in with mobile + DOB)
- **Nav:** Sidebar
- **Purpose:** View homework assigned to the student’s current class for a selected date.
- **Rules:**
  - Date picker loads assignments for that **assigned date** (`GetStudentHomeworkPage`); grouped by subject.
  - Empty state when no enrollment or no homework for the date.

### `/student/exams`
- **Who:** Student (signed in with mobile + DOB)
- **Nav:** Sidebar **Exam timetable**
- **Purpose:** Read-only list of **published** exam sessions for the student’s **current enrollment class**.
- **Rules:**
  - Data from `GetStudentExamTimetablePage` (student id from session; org from resolver).
  - Only **Published** exam series and **Published** sessions for the enrolled class; no draft/scheduled items, no other students’ data, no cross-org rows.
  - Unpublished exams are never returned even if the client guesses session IDs.

### `/student/timetable`
- **Who:** Student
- **Nav:** Sidebar
- **Purpose:** Class weekly timetable and daily periods table.
- **Rules:**
  - Date picker loads effective schedule for that day (`GetStudentTimetablePage`).
  - Shows subject, teacher, **room name** (resolves `staff_schedules.room` → `school_rooms.name`; not raw room id); substitute/leave badges when applicable.
  - Weekly grid highlights the selected weekday column.

### `/student/notifications`
- **Who:** Student
- **Nav:** Sidebar
- **Purpose:** Calendar today/upcoming closed or half days plus admin notices (`all` + `student`).
- **Rules:** Student layout uses a compact hero header, today strip, timeline for upcoming non-working days, and notice cards with left accent; empty state when no notices.

### `/student/fees`
- **Who:** Student (signed in with mobile + DOB/PIN)
- **Nav:** Bottom nav & sidebar **Fees**
- **Purpose:** Read-only fee status, pending balance, fee plan/scholarship info, and student ledger lines via `GetStudentFeePage` (shared fee builder with `GetParentFeePage`, scoped to `users.profile_id`).

### `/student/profile`
- **Who:** Student
- **Nav:** Sidebar (when student layout is used).
- **Purpose:** Profile.

## Parent

**Portal status:** **MVP live** — `/parent/*` (including `/parent/schedule` + `/parent/timetable` and `/parent/results` + `/parent/exam-results` route aliases), Student & parent tab on `/signin`, APIs under `api/campusza/Parent` and `GetParent*Page`. `ParentPageService` delegates homework, timetable, exam timetable, and fees to internal org-verified helpers after checking caller + child link (`RequireParentApiAsync` + `RequireLinkedStudentAsync`), and `useParentStudent` / `auth-session` clear stale child IDs on session changes so background requests never fail with `Sign-in email is required` or `You are not authorized for this student`. Link management on **`/admin/students/:id/parents`** → **Parent portal access**.

---

## Cross-cutting rules

| Area | Rule |
|------|------|
| **Student portal reads** | `GetStudentHomeworkPage`, `GetStudentTimetablePage`, `GetStudentExamTimetablePage`, **`GetStudentDashboardPage`** require session **email**; server rejects **`parent`** and **`staff`** roles (parents use **`GetParent*`** only). Students may only read their own **`studentid`** (resolved from **`users.profile_id`** on dashboard). Student and parent screens reuse a recent copy of homework, timetable, notices, attendance, published exams, and published results for a few minutes, and they do not reload just because the browser tab regained focus. After staff or admin save homework, timetable, leave, notices, calendar, attendance, or exam results, those screens load the new data on the next visit. |
| **Shared school reads** | Homework, published exam dates and results, class timetable and substitutes, holidays, and notices are reused for a short time per school. A save, publish, cancel, reopen, or delete for that school refreshes the matching data immediately. One school's cached data is never shown to another school. Signed-in account checks reuse the active user for about a minute and refresh immediately after a profile, role, password, PIN, or active-status change. |
| **Academic year** | Sidebar **Academic year** (admin, admin staff, and staff) lists each year once for the signed-in organization. It is stored in the browser and stamped on creates and updates the same way **organization id** is. School activity (classes, terms, enrollments, fees, attendance, homework, exams, calendar, notices, leave, timetable, replacements) is saved against that year. Organization, users, reference lists, rooms, subjects, and staff/student **profiles** stay organization-level; a person’s year placement is the enrollment, not the profile. |
| **Replacements** | One active replacement per schedule + **date**; status `active`, `is_active` true. |
| **Staff ID** | Page APIs resolve staff via session `staffId` or email → `ResolveStaffIdAsync`. |
| **Assets** | Org files live in **`organization_assets`** (metadata + storage key). Upload via API → store **`photo_asset_id`**, **`logo_asset_id`**, or **`document_uploads.asset_id`**. Max **25 MB**; images, PDF, common Office docs. Local disk under server **`AssetStorage/`** when S3 is off; enable **`ApplicationSettings:awss3config:iss3enabled`** for S3. Download: `GET .../OrganizationAsset/Download/{id}?organizationid=&email=`. |
| **Migrations** | Run SQL in `backend/Campusza/Database/migrations/` before using new columns (e.g. **`add_student_fees.sql`**, homework, school calendar, **organization_assets**). For faster homework, enrollment, exam, notice, and attendance lookups, also run **`20261223_add_cache_hot_path_indexes.sql`**. The app works without that file; the indexes only make those reads faster. |
| **API** | Frontend: `frontend`; backend: `backend/Campusza` (.NET). Restart API after server changes. Production must set `JWT_SECRET` (or `Jwt__Secret` / `ApplicationSettings__jwtsecret`) to a unique secret of at least 32 characters. Local development uses a built-in secret when none is set. |
| **Email** | SMTP via `Mail` (or `Email:*` / `CAMPUSZA_SMTP_*` env) in `appsettings.json`. Invite/reset links resolve from `CAMPUSZA_PUBLIC_BASE_URL` / `App:PublicBaseUrl` / live HTTP request (`X-Forwarded-Host`, `Origin`, `Referer`, or non-localhost `Host`) before falling back to `ApplicationSettings:frontendBaseUrl`. Used for staff/admin initial setup, forgot password, and password-changed notices. Students use mobile + DOB/PIN, not email reset. |

---

## Changelog

| Date | Area | Change |
|------|------|--------|
| 2026-12-23 | Performance | Shared school reads and signed-in account checks are cached briefly and refresh after writes. Student and parent screens keep recent homework, timetable, notices, attendance, exams, and results without reloading on tab focus. |
| 2026-12-23 | Auth | Sign-in issues a JWT. Protected APIs require that token, load the user from the database, and enforce role and organization on the server. |
| 2026-12-23 | Dead code cleanup | Removed unused screens, mock data, legacy fee/grade/certificate/settings APIs, and Appointza payment/SMS/B2B leftovers. Live routes are unchanged. `/staff/grades` and `/staff/documents` stay as URL-only staff screens. |
| 2026-12-23 | Cross-screen fixes | College exam planner links go to `/admin/courses`. Settings is owner-admin only. Notifications tab describes real notice and fee-reminder paths. Parents tab can link legacy parent accounts. Former students can be found and re-admitted. Attendance warns on closed/half days and uses org-local today. Holidays route documented as `/admin/calendar`. Scheduled exam series can publish dates from the list. |
| 2026-12-05 | UX pass (P1–P3) | **Approvals:** `/admin/approvals` + sidebar link; Submit marks / Approve on Marks; owner publish auto-approves complete registers; friendly class labels (no GUIDs). **Timetable:** teacher optional (“Not assigned yet”), class room prefilled, missing-field list. **Classes/rooms:** room reuse allowed, Not set + inline + New room, capacity blank by default; cards show Teacher or Mentor only with “Not assigned”; Students enrolled. **Exams:** past series → Completed; hide Publish exam dates after published; Marks status Dates/Results published. **Students:** add-form defaults current year, gender required, next roll; Import students link. **Fees:** reminder posts guardian notices; receipt PDF + roll + cashier name. **Notices:** Guardians audience + edit posted notices. **Parent/student:** upcoming exams filter; PIN confirm + trivial block; Forgot PIN link; parent greeting Parent of child; schedule empty state; skeletons; leave link `?tab=leave`; promotion Select a class / disable Run until selected. |
| 2026-12-04 | Polish fixes (11 items) | Class timetable hides bell-schedule warning once periods exist and notes bell times are optional; Add Schedule de-duplicates subjects by name and keeps pre-filled day/time editable; `ClassStaffPicker` shows clean staff names without raw numbers; Parent Fee tile displays due balance (e.g. `INR 600 due`) and Parent Attendance tile is labeled `Last 30 days`; `/student/profile` displays student Attendance % and days; Admin Fees Receipts loads immediately on open; Staff Dashboard `Next Class In` falls back to the next upcoming slot (e.g. `Mon 8:00 AM`); `StaffClassAttendanceSection` counts saved rows separately from unsaved selections and shows `Attendance saved` toasts consistently; staff email is read-only on `/staff/profile` (client + server). |
| 2026-12-04 | School & college fixes (16 items) | **Auth/URLs/Org scope:** `User/CheckMobile` lets returning students/guardians sign in with mobile + PIN (with DOB/PIN toggle and clearer mismatch errors); `EmailService.ResolveFrontendBaseUrl` resolves public URL from config/request host instead of localhost; `useOrgType` skips `/college/Institution` while signed out and `CheckSignInEmail` supplies account org type cleanly. **Staff leave & timezone:** `StaffLeave` nullable DTO + `applieddate` / academic-year fallback fix `400` validation errors with field-level errors; org registration & `ExamOrganizationTimeService` standardize on `Asia/Kolkata` (`Next class in`, attendance dates, notices); `AttendanceCompletionRules` requires saved `attendanceid` + non-blank status. **Teacher UX & rooms:** Staff classes & timetable resolve room UUIDs to `school_rooms.name`; zero-class empty state says `"You have no classes yet. Your admin needs to assign you."`; `AdminClasses` removes duplicate plain-text Teacher box and uses Semester/Section wording in college mode; college setup wizard defaults semester dates; `StaffNotifications` supports teacher class notices; `Profile` allows teachers to edit name, phone, and photo; `StaffStudents` hides student phone numbers and admin-only add/edit/promote/transfer controls. **Fees/Attendance/Results/Schedule:** Added searchable Admin Receipts table (`FeeBilling/Receipts`) and student/parent payment history & View/Download receipts (`StudentFeeSummaryHelper` + `FeeBilling/Receipt` ownership check); attendance `%` computes from any recorded days (`>= 1` record) and normalizes `REF_ATT_STAT_*` codes; Marks register shows helpful admin link / teacher prompt when sessions are missing; `resolveGradePeriodsForClass` matches grades by ID/name/code/semester; Student/Parent results show `"No results published yet."`; Parent greeting adapts to local time. |
| 2026-12-04 | Launch blockers (P1 fixes) | Staff **Invite to app** returns a copyable one-time `/auth/setup-password?token=...` link (and marks admin-verified) when email is off or SMTP fails, and `/signin` explains when email is off; added `/student/fees` (`StudentFees` + `GetStudentFeePage` + nav/bottom-tab/dashboard links); added `/parent/timetable` & `/parent/exam-results` route aliases; fixed `ParentPageService` calling student-gated endpoints without caller context (`Sign-in email is required`) and cleared stale `campusza_parent_active_student_id` + guarded `useParentStudent` (`You are not authorized for this student`); `BuildFeeStatusLabelAsync` reads real `student_fees` via shared `StudentFeeSummaryHelper`. |
| 2026-12-02 | School onboarding fixes | Exam series save validates assessment type before DB calls, auto-picks default ref, shows spinner/toast with 20s client timeout & shorter Postgres connect retries, displays selected term range below date pickers with `min`/`max` + `"Add a term"` link; onboarding term step defaults full-year term (`1 Jun – 31 Mar`) or 1–3 term split; DOB fields use `dd/mm/yyyy` masked input; Fees unified **Add fee** merges Whole class (fee plan) and One-off for selected students; Recent promotions shows `fromYear class → toYear class`; promoted classes report `0` current + `X student(s) completed` without stale `current_enrollment`. |
| 2026-11-28 | Launch blockers & polish | Staff save checks `pg_constraint` outside write transactions, blocks duplicate emails cleanly, and maps college `Faculty` role reliably; exam planner hides unlinked subjects and shows `section/semester` inline links; `describeApiError` extracts ASP.NET validation errors and SQLSTATE codes; Recent promotions resolves and shows `from → to` academic years; `parseIndiaDob` validates calendar dates and fee hints match layout. |
| 2026-11-20 | All-years visibility | Bypassed sidebar year stamping when `listallyears` is set; added backend `listallyears` to student fees, attendance, and admin students page; fixed per-student attendance date deserialization; current enrollment lookup works across years and Academic Section falls back to class suffix. |
| 2026-11-20 | Pre-launch | Onboarding room sticks to first class/section (room id + Finish gate); Fees Balance + Fee plan vs Create fees copy; college org-aware labels; completed classes show historical student counts; exam/payment/signup/promote spinners; Publish on series detail; single Active term; DOB hint; promote checkboxes default on; Overview “No attendance yet”. |
| 2026-11-20 | Student Overview | Clicking a student from Students defaults to Overview; grouped Overview cards by enrollment (year + semester/class) newest first with per-placement attendance, exam, fee, and promotion matching. |
| 2026-11-20 | Promotion UX | Students All-years exposes all classes and resets class filter on year switch; Move students loads all years and refreshes terms on focus/create; College Next semester shows exact enrolled student count plus unpaid-fee and unpublished-mark warnings; org-aware Recent promotions card. |
| 2026-11-20 | College wording & Attendance | Shared `useOrgType` hook eliminates school-label flash across admin screens; finished college labels on Settings, Academic structure, and Student edit/fees; Mark All Present merges per person, handles errors, and updates week bars immediately. |
| 2026-11-20 | Student profile | Default **Overview** tab shows enrollment, attendance, exams, and fees for every year; dedicated Attendance and Results tabs; Fees shows Balance; Academic Section resolves names. |
| 2026-11-20 | Promotion | Confirm modal + recent promotions on Move students and Next semester; From year dropdown; Add class reloads terms; college Promote disabled when next term missing. |
| 2026-11-20 | Students list | Sidebar year refetch; This year / All years toggle. |
| 2026-11-20 | College wording | Settings General and Academic structure use college labels; marks/onboarding avoid school-label flash; Mark All Present passes academic year so week bars refresh. |
| 2026-11-19 | Students | A college student list opens with a programme, batch, and section picker. |
| 2026-11-18 | Dates | Dates on setup, fees, homework, and attendance show as 1 Jul 2026. |
| 2026-11-18 | Classes | The class list says it is loading the year instead of asking you to choose one. |
| 2026-11-18 | Students | The missing-field message says sign-in mobile. |
| 2026-11-18 | College | Setup wording uses department, programme, semester, faculty, HOD, and class advisor. School grades stay hidden. |
| 2026-11-18 | College | Setup creates a programme, batch, and section. Exams and Add Student use that section, and its subjects. |
| 2026-11-18 | Sidebar | The signed-in owner's name from registration is shown, such as Test Owner. |
| 2026-11-18 | Staff | Inviting a teacher shows a spinner, then "Invite sent to" their email, or the send error. |
| 2026-11-18 | Sign in | An empty staff or student sign-in asks for the missing email, mobile, or password. |
| 2026-11-18 | Setup | The wizard asks for the first class, then selects that academic year as 2026-27. |
| 2026-11-18 | Fees | Recording a payment shows the student, fee, and balance, then a receipt with print and done. |
| 2026-11-18 | Students | Add Student marks required fields, and sign-in uses the student's mobile on the form, the sign-in page, and the import sheet. |
| 2026-11-18 | Students | Adding a student no longer shows the date of birth as a password. |
| 2026-11-18 | Attendance | This week's attendance bars use saved marks, or say none were taken yet. |
| 2026-11-18 | Exams | Half-day exam end time is a setting. The exams page no longer mentions settings JSON. |
| 2026-11-18 | Classes | Student, parent, homework, and exam screens show "Class 1-A · Roll no. 1 · 2026-27" and hide numeric class ids. |
| 2026-11-18 | Profile | Student and parent profile shows the real name, class, roll number, and photo, and hides the generated email. |
| 2026-11-18 | Lists | Student, fee, and attendance lists show a placeholder until loading finishes. |
| 2026-11-18 | Students | Saving a student no longer copies the signed-in admin's email into the student record. |
| 2026-11-18 | Students | Edit form keeps typed values across tabs, names the tab when a required field is missing, and shows Saved. |
| 2026-11-18 | Sign in | The first phone and date-of-birth sign-in must be followed by a PIN, a password, or a text code. |
| 2026-11-18 | Staff | Invite to app emails a set-password link. Cards show Not invited, Invited, or Active. |
| 2026-11-18 | Fees | Fee plans, concessions, receipts, dues, and a daily collection report. The due date saves as the day you pick. Reminders are not sent. |
| 2026-11-18 | Import | Students and staff can be checked, imported, and exported from Excel. A missing class is an error. Imported students get a random password, not their date of birth. |
| 2026-11-18 | Setup | School setup asks for at least one room before the first term. |
| 2026-11-14 | Sign out | Sign out keeps the sidebar academic year. The old Analytics address and its batch id are not kept. |
| 2026-11-14 | Signup | Organization type offers School and College. |
| 2026-11-14 | College | The Analytics screen is removed from the college menu and from Batches. |
| 2026-11-14 | Download | A school downloads one Excel file per academic year. A college downloads one Excel file after a course duration is complete. |
| 2026-11-14 | Leave | Recording leave uses the signed-in person. An admin can record it for a chosen staff member. A staff member applies on their own profile. |
| 2026-11-14 | Scale | Student and fee lists show 50 rows at a time for the sidebar year. Analytics totals one batch in the database and loads fee lines for the open student. Attendance keeps a saved present/marked total. |
| 2026-11-14 | Analytics | A college batch has one screen for students, attendance, and fees still to pay. |
| 2026-11-14 | Next semester | The last semester of a course shows Complete. Promote stays only while another semester remains. |
| 2026-11-14 | Courses | Each subject on a semester can be removed. It stays in the shared list and can be added again. |
| 2026-11-14 | Courses | A semester can pick a subject already created, or add a new code and name that other semesters can pick later. |
| 2026-11-14 | Classes | Add staff, room, year, term, grade, and section forms inside a dropdown can be clicked field by field. |
| 2026-11-14 | Classes | Academic year, term, grade, and section dropdowns end with Add, so each can be created in the list. |
| 2026-11-14 | Classes | Class mentor and assistant mentor dropdowns end with Add staff, using the same required fields as the staff page. |
| 2026-11-14 | Classes | The room dropdown ends with Add room, so a new room can be typed and saved in the list. |
| 2026-11-14 | Navigation | Menu labels and order use everyday words: Classes, Period times, Class timetable, Holidays, Notices. College uses Sections, Batches, and Next semester. School Move students is hidden for a college. Students see Exams. Parents see Attendance and Fees. |
| 2026-11-14 | Exams | The exam series term dropdown shows the term name with its academic year. |
| 2026-11-14 | School terms | One school year can hold Term 1, Term 2, and Term 3. Classes stay for the year; calendar, exams, fees, and bell times are per term. |
| 2026-11-14 | Classes and timetable | Class cards and the timetable both follow the sidebar academic year. |
| 2026-11-14 | Bell schedule | Bell periods are stored with academic year and term so the page can load. |
| 2026-11-14 | Settings references | Lookups, including academic years, are saved with the organization id and listed by that id. |
| 2026-11-14 | Sidebar | Academic year list shows each year once for the signed-in school or college. |
| 2026-11-13 | College | Each student keeps promotion history for every semester they have already completed. |
| 2026-11-13 | School calendar | Term list shows every term and opens the term that contains today. |
| 2026-11-13 | Settings references | Lookup lists stay on the organization even when the organization id is not a number. |
| 2026-11-13 | College | Courses, admission batches, and batch promotion for college and university. School screens stay on year, grade, and class. |
| 2026-11-19 | Admin shell | Direct admin URLs show the app shell with Loading… until the academic year is ready. |
| 2026-11-19 | Import | College student template uses a full Section name (or programme/batch/semester/section columns). |
| 2026-11-19 | Sign-in | Student mobile not found message; PIN step after DOB; dates as 18 Nov 2026; DOB dd/mm/yyyy. |
| 2026-11-19 | Sign-in | Public page uses neutral Campusza wording; does not read school/college from localStorage. |
| 2026-11-19 | Register | Clears any existing session on open/after save so /signin cannot reopen the old org. |
| 2026-11-19 | Register | Org name placeholder: Enter your school or college name. |
| 2026-11-19 | Onboarding | College wizard hides Grade; uses Section/Semester wording and Add sections. |
| 2026-11-19 | Fees | College fees search/filter/create dialog use section wording. |
| 2026-11-19 | Exams | Plain 3-step help; college toasts/marks use section; series created wording fixed. |
| 2026-11-19 | Students | Add Student always shows Student added toast before list refresh (school and college). |
| 2026-11-19 | Exam seating | Header shows subject · date · time instead of a truncated session id. |
| 2026-11-19 | Classes | School class cards hide the All Subjects field. |
| 2026-11-19 | Loading | Timetable/fees/seating/student detail show Loading or skeletons until fetch finishes. |
| 2026-11-19 | Exam planner | Prefill dates from saved sessions including Published; explain lock when published. |
| 2026-11-19 | Fees payment | Record payment defaults date to today; amount placeholder is pending balance. |
| 2026-11-19 | College wording | Shared terminology map: Faculty, Section, Semester, Guardian; signup review shows College; fees/import/sign-in/sections use it. |
| 2026-11-19 | Loading | Admin boot, timetable, marks, seating, fees, and college programme show skeletons on first paint. |
| 2026-11-19 | Onboarding | Finish/term save refreshes academic year context so Students sees the year without reload. |
| 2026-11-19 | Exams | Single Publish exam dates action (schedule+publish); Marks uses Publish results. |
| 2026-11-19 | Fees | Record payment example date uses today. |
| 2026-11-19 | Onboarding | School exam types add Unit Test 1/2, Half-yearly, Annual. |
| 2026-11-19 | College wording | Timetable/calendar nav, wizard terms, schedule Class View, student edit; wait for org type before school/college labels. |
| 2026-11-19 | Settings | Academic structure student counts match Classes live enrollment. |
| 2026-11-20 | Loading | Schedule batches refs+periods in one load; Classes parallelizes page/staff/rooms; Attendance week uses one year-scoped range query. |
| 2026-11-20 | Timetable | Add Schedule room list uses school rooms master (names), not filtered-out reference stubs. |
| 2026-11-19 | Timetable | Add Schedule always has Class; teacher labels drop trailing dash; empty Staff subjects hidden. |
| 2026-11-19 | UI labels | Fees, period times, timetable, classes, and rooms hide raw numeric/UUID ids; show names only. |
| 2026-11-19 | Exam marks | Score entry enabled from Pending; typing a score sets Present with an inline hint. |
| 2026-11-19 | Exam seating | College seating header resolves course subject names from class subjects (same as marks). |
| 2026-11-19 | Exam marks | Register header is Register — Subject, Class/Section; college columns resolve course subject names. |
| 2026-11-19 | Attendance | Week bars use Mon–Sun per-day roster fetches so today's marks show after save/reload. |
| 2026-11-19 | Exams / onboarding | Wizard first class copies subjects onto grade + class; eligibility accepts scoped grade subjects; timetable offers Add it now. |
| 2026-11-19 | College wording | Finish org-type term map on fees, exams, marks, attendance, dashboard, student app, import, onboarding, sign-in after register. |
| 2026-11-19 | Dates | Exam All sessions and other list dates use shared short formatter (21 Nov 2026). |
| 2026-11-19 | Sign-in | After PIN: Student app vs Guardian view explained with short subtitles. |
| 2026-11-19 | Admin exams | College series detail uses a Section picker and section wording instead of an empty Grade list. |
| 2026-11-19 | Admin onboarding | College checklist uses programme/batch; reuse course code; Save programme spinner; stop grade-based redirect. |
| 2026-11-19 | Admin students | Student save/import map semester check failures to a plain message; empty semester type is unset. |
| 2026-11-19 | Admin students | College roster always opens; Add Student uses programme/batch/section; onboarding no longer requires school grades for college orgs. |
| 2026-11-11 | Admin students | Student edit routes `/admin/students/:id/:tab` (fees, documents, etc.). |
| 2026-11-11 | Admin students | Fees tab: **Mark paid** / **Record payment** updates `paid_amount` → status. |
| 2026-11-11 | Admin students | Edit **Fees** / **Documents**: removed year/term bar; fetch all for student; add uses current enrollment. |
| 2026-11-13 | Settings terms | Academic terms dates show as 1 Jan 2017 – 13 Mar 2017. |
| 2026-11-13 | Settings terms | Academic terms list shows every term, not only the sidebar year. |
| 2026-11-13 | Academic year | Every select, save, update, and delete request includes the sidebar academic year id. Lists match that id or the year name. |
| 2026-11-13 | Academic year | Creates and updates stamp the sidebar academic year, like organization id. Attendance, homework, notices, calendar, leave, schedules, and replacements store that year. |
| 2026-11-13 | Admin attendance | Attendance Select sends sidebar academic year id; roster (students and linked staff) comes from that year, including unmarked people. |
| 2026-11-13 | Admin attendance | Student roster from current enrollments; stable filters (no reload loop); status not only `active`. |
| 2026-11-13 | Admin attendance | Students/staff lists scoped by sidebar academic year. |
| 2026-11-13 | Admin nav | Sidebar academic year scopes students, classes, fees, bell schedule. |
| 2026-11-13 | Admin students | Removed Fees / promotion / transfer tabs; roster only on `/admin/students`. |
| 2026-11-13 | Admin fees | Removed archive action from org-wide `/admin/fees` ledger table. |
| 2026-11-11 | Admin fees | `/admin/fees` **Create fees** dialog (year required; term/class/student optional); inline create removed. |
| 2026-11-11 | Nav / fees | **Fees** under People & Students (`/admin/fees`); **Fees** tab on `/admin/students` ledger view. |
| 2026-11-11 | Admin students | Split **Fees** and **Documents** tabs; year/term scope for ledger and document issue/collect status. |
| 2026-11-11 | Bell schedule | Periods and grade-subject setup scoped by org, academic year, and term; timetable uses class year/term. |
| 2026-11-11 | Admin students | Fees & docs tab: ledger first; profile fee labels collapsed optional; docs point to class config. |
| 2026-11-11 | Student fees | `student_fees` ledger: manual **Save**, **Deactivate** (soft), **GenerateForClass** from class config; parent fee lines. |
| 2026-11-10 | Admin students | Edit student: **History** tab (per-student enrollments, transfers, promotions); **Fees & docs** single tab. |
| 2026-11-10 | Admin students | **Transfer history** tab on `/admin/students`; API `SelectTransfers` lists org `student_transfers`. |
| 2026-11-10 | API / dashboard | SPA requests auto-send session **email** + **organization id**; admin dashboard resolves org from email when needed. |
| 2026-11-10 | Admin onboarding | Term step: no duplicate term name for same academic year; auto-suggest name when year changes. |
| 2026-11-10 | Sign-in / parent | **One login per student** (mobile + DOB): shared **Student & parent** tab; guardians use `/parent` with student session. |
| 2026-11-10 | Admin promotion | **To year / To class** dropdown footers on `/admin/promotion`: add year and add class inline. |
| 2026-12-07 | Admin fees | Reorganized `/admin/fees` into tabs: **Fees** (ledger), **Dues & Reminders**, **Setup**. Send reminder creates `school_notices` with `student_id` for guardian targeting. |
| 2026-12-07 | Receipts | Receipt shows roll number (from enrollment), cashier display name (from staff/user), and Download produces real PDF (not HTML). |
| 2026-11-11 | Lifecycle QA | PostgreSQL end-to-end lifecycle integration tests (`LC6-` fixtures); CI workflow template for integration runs. |
| 2026-11-11 | Enrollment security | Trusted org resolution, mandatory tenant filters, parent/student read scope, lifecycle advisory locks, blocked direct enrollment insert. |
| 2026-11-10 | Re-admission | **`ReEnrollStudent`** reuses student id/admission number; eligible **transferred** / **inactive** only; new current enrollment + audit row. |
| 2026-11-11 | Admin promotion | Distinguished in-school **Transfer** vs bulk **transfer out** / **left school**; placement cleared and promotion history without fake target class. |
| 2026-11-10 | Admin promotion | Promote/repeat use **to academic year** for new enrollments; source must match year/class/section; admin API sends `fromSection` when set. |
| 2026-11-08 | Student enrollments | Partial unique index: one current enrollment per student per organization; migration `add_student_enrollments_one_current_per_student.sql`. |
| 2026-11-02 | Student timetable | `GetStudentTimetablePage` shows school room **name** instead of room id. |
| 2026-11-02 | Student dashboard | Learning dashboard at `/student`; `GetStudentDashboardPage`; 5-tab nav; shared attendance/homework/exam/notice rules. |
| 2026-11-02 | Parent portal | MVP: parent login, `parent_student_links`, dashboard, attendance/homework/schedule, published results, notices, read-only fees; admin Parent access tab. |
| 2026-11-02 | Admin dashboard | Actionable widgets (absent, leave, exams, risk lists, notices, draft marks); shared `DashboardInsightService` rules. |
| 2026-11-02 | Staff dashboard | Pending attendance/homework/marks, attention list, leave apply; completion = all students marked. |
| 2026-10-31 | Admin settings | General tab: brand color picker from school logo (`brand_primary_color`); student app theme uses saved color. |
| 2026-10-31 | Admin settings | General tab: school profile + logo upload (`logo_asset_id` / organization assets). |
| 2026-10-31 | Admin settings | References sidebar limited to onboarding/school lookups (not every DB category). |
| 2026-10-31 | Admin settings | **Academic structure** tab: year picker → terms and classes per term. |
| 2026-10-31 | Auth / staff | Staff job role **Administrator** maps to **`users.role` = `admin_staff`** (admin UI); synced on staff save and login. |
| 2026-10-31 | Admin platform | School list shows **Admin** name and **Mobile** per organization on `/admin/platform`. |
| 2026-10-31 | Admin platform | Platform fee per student is **per organization** (`organization_platform_pricing`); edit on each school row. |
| 2026-10-31 | Admin platform | Platform **fee per student** (per year or per term) on `/admin/platform`; `SavePlatformStudentPricing`. |
| 2026-10-31 | Admin platform | Super admin sidebar shows only **Registered schools**; route guard limits admin UI to `/admin/platform`. |
| 2026-10-31 | Admin platform | `/admin/platform` + sidebar **Registered schools**; `isfactory` persisted in localStorage; `GetSuperAdminFlag` sync. |
| 2026-10-31 | Admin dashboard | Super admin (`isfactory`) sees platform overview: schools registered + org list on `/admin`. |
| 2026-10-31 | Auth | `users.isfactory` super-admin flag; login returns `isfactory`; seed script for platform admin account. |
| 2026-10-31 | Student shell | Saved brand color applies to bottom nav, buttons, icons, gradients, and sidebar via CSS theme tokens. |
| 2026-10-31 | Assets | Central **`organization_assets`** table + upload/select/download API; optional FKs on staff/student photos, org logo, document uploads. |
| 2026-10-31 | Sign-in | First-time staff/admin: **Set password** on sign-in sends email link; no multi-step banner. Forgot uses same flow on page. |
| 2026-10-31 | Auth / email | Gmail SMTP (`Mail` in appsettings); setup + forgot/reset links for admin/admin_staff/staff; frontend base URL for email links. |
| 2026-10-31 | Student mobile nav | Student uses bottom tab bar on mobile; sidebar remains on lg+ screens. |
| 2026-10-31 | Student notifications | Refined student notifications layout (hero, today strip, timeline, notice cards). |
| 2026-10-31 | App auth | Stricter session validation, dashboard guard, 401 → sign-in, return URL after login. |
| 2026-10-30 | Admin promotion | Close prior enrollment uses valid enrollment_status values on promote (fixes DB check constraint). |
| 2026-10-30 | Admin promotion | Source class list matches enrollments (section id/name, duplicate class names by year). |
| 2026-10-30 | Admin students | Academic year + class filters; roster columns split by year and class; add form class scoped to year. |
| 2026-10-30 | Admin promotion | Promote API uses internal student id; new enrollment year from selected target academic year. |
| 2026-10-30 | Admin students / promotion | Roster shows current enrollment via class join; promote/transfer rewrite enrollments in a transaction and sync student placement. |
| 2026-10-30 | Admin classes | Class homeroom uniqueness scoped to **academic year** (room picker and save API). |
| 2026-10-30 | Admin nav | Dedicated **Exams** sidebar group (Exam series, Exam marks). |
| 2026-10-30 | Admin nav | **Classes** under People & Students (removed empty Academic Management group). |
| 2026-10-30 | App auth | Landing `/` redirects to role home when `campusza_user` is in the browser. |
| 2026-10-30 | Admin settings | Rooms and terms managed inline on References; standalone `/admin/rooms` and `/admin/terms` removed (redirect). |
| 2026-10-30 | Admin settings | References sidebar lists School rooms & Academic terms with counts and open links. |
| 2026-10-30 | Admin settings | References tab links to Terms/Rooms; hides `room_number` and `term_status` categories. |
| 2026-10-30 | Admin classes | Inline **Add room** on create/edit class when no rooms (quick name + capacity). |
| 2026-10-30 | Rooms / classes | Class and onboarding room pickers use Admin → Rooms only; Settings hides `room_number` reference category. |
| 2026-10-30 | Staff students | Refined roster UI — stats pills, class hero, mobile cards, cleaner table. |
| 2026-10-30 | App auth | Protected admin/staff/student routes; sign-in redirect when session missing or already logged in. |
| 2026-10-30 | Admin exams | Cards/List toggle and search on series list; cleaner actions (Schedule, Publish, overflow menu). |
| 2026-10-30 | Admin exams | Schedule/Publish (active) from edit dialog; buttons enabled only when allowed; Published shown as active for students. |
| 2026-10-29 | Exam marks register | Admin/staff caller resolved from campusza users.email + role (not UserAccount userid). |
| 2026-10-29 | Rooms | Optional seating grid may be smaller than capacity; grid cannot exceed capacity. |
| 2026-10-29 | Rooms | Migration import skips `room_number` reference rows with null `organization_id`. |
| 2026-10-29 | Rooms | Unified room tenant checks, grid validation, timetable stores room id; migration backfills staff_schedules; `SchoolRoom` + `ExamRoom` share one service. |
| 2026-10-29 | Rooms | Clarified single room pool: any room for class, timetable, or exams (no separate exam-room type). |
| 2026-10-29 | Exam module (Phase 5) | Tenant org/email binding, invigilator overlap checks, mark concurrency tokens, Phase 5 tests, register UX confirmations, optional index migration. |
| 2026-10-29 | Exam module (Phase 4) | Class marks register UI; GetRegister/SaveRegister/Submit/Approve/Reopen; results publish/revoke; student results; hall ticket API; audit; tests. |
| 2026-10-29 | Exam module (Phase 3) | Exam rooms master, session room allocation, auto/manual seating, invigilators; admin `/admin/exam-rooms` and session seating UI. |
| 2026-10-29 | Exam module (Phase 2) | Admin `/admin/exams` + series detail; student `/student/exams`; validation (calendar, overlap, term dates); `GetAdminExamsPage` / `GetStudentExamTimetablePage`; unit tests for calendar/overlap/publication rules. |
| 2026-10-29 | Exam module (backend) | Phase 1: PostgreSQL exam tables, audit log, series/session/room/mark APIs (`ExamSeries`, `ExamSession`, `ExamRoom`, `ExamMarks/SaveRegister`). No admin/student UI yet. |
| 2026-10-15 | Dev | `campusza-urls.json` served from `public/` in Vite dev (no proxy when API down). |
| 2026-10-15 | Admin students | Restored `/admin/students/:id` page (`AdminStudentDetail` + detail panel). |
| 2026-10-15 | Admin students | Removed gradient initial circle beside names in roster table. |
| 2026-10-15 | Admin staff | Staff cards: gradient accent bar, avatar initials, role/subject color chips. |
| 2026-10-15 | Admin staff | Staff roster UI polish: card headers, icon actions, inline search, tighter grid. |
| 2026-10-15 | Admin staff | Roster and search cards: no shadow; darker zinc border; inline edit uses primary border only. |
| 2026-10-15 | Admin nav | Sidebar active item: no tinted/orange background—white bar, orange label/icon only; neutral gray hover. |
| 2026-10-15 | Admin nav | Removed duplicate role badge above nav; role shown in sidebar user footer only. |
| 2026-10-15 | Admin nav | Sidebar polish: sentence-case groups, chevron expand, nested guide line, cleaner footer. |
| 2026-10-15 | Admin nav | Sidebar nav: soft orange active tint, outline icons (no filled tiles). |
| 2026-10-15 | Admin nav | Settings and My Profile under collapsible **Administration** group (same as other sidebar sections). |
| 2026-10-15 | Admin nav | Sidebar grouped into collapsible sections (People, Academic, Timetable, Teaching, Administration). |
| 2026-10-15 | Admin promotion | Sidebar **Promotion** screen (`/admin/promotion`) for bulk promote and single transfer. |
| 2026-10-13 | Admin classes | Edit form: mentor names without trailing dash, room/mentor IDs resolved, assistant mentor **No Assistant Mentor** when empty. |
| 2026-10-13 | Admin classes | Class **Edit** is inline on the card (same fields as before); edit dialog removed. |
| 2026-10-13 | Admin classes | Class cards use Edit/Delete icons; view-details (eye) menu removed. |
| 2026-10-13 | Admin classes | Class roster cards show full class summary (year, term, mentors, schedule, etc.). |
| 2026-10-13 | Admin schedule | **Class View** tab with class cards and weekly grid (mirrors Staff View). |
| 2026-10-13 | Bell schedule | Match classes to grade by reference id or name so UKG classes appear in staff step. |
| 2026-10-13 | Bell schedule | Step 1 subjects → save → Step 2 staff per class; Save all classes; staff filtered by subject when possible. |
| 2026-10-13 | Admin schedule | Auto-generate filters classes by selected grade (UKG id/name); classes hidden until a grade is checked. |
| 2026-10-13 | Admin schedule | Auto-generate starts with nothing selected; removed bulk Select All on apply-timetable targets; staff view has no default “all”. |
| 2026-10-13 | Admin staff | Department required on save; inline error if not selected. |
| 2026-10-13 | Admin staff | Roster **Edit** is inline on the card (Save/Cancel); one card at a time. |
| 2026-10-13 | Admin staff | Roster cards show full staff fields; Edit/Delete on card; view-profile removed. |
| 2026-10-13 | Admin staff | Add and edit are full screens (`/admin/staff/new`, `/admin/staff/:id/edit`), not dialogs. |
| 2026-10-13 | Admin dashboard | Loads via `GetAdminDashboardPage` (page or dashboard); falls back to `GetStats` on older API builds. |
| 2026-10-03 | Student timetable | Sidebar route `/student/timetable` — class weekly grid + daily periods table. |
| 2026-10-03 | Student homework | `/student/homework` fetches class homework by selected date (`GetStudentHomeworkPage`). |
| 2026-10-03 | Admin students | Edit view replaces list (full-width panel); Back to students returns to roster. |
| 2026-10-03 | Admin students | Split layout: list left, full tabbed edit panel on right (no modal). |
| 2026-10-03 | Admin students | Per-row Edit opens tabbed student dialog; enrollment context on page API. |
| 2026-10-03 | Staff students | Add student auto-resolves next free roll number; avoids duplicate roll DB error. |
| 2026-10-03 | Student auth | Student login: mobile + date of birth (not OTP); `LoginWithMobile` API. |
| 2026-10-03 | Staff students | Tabbed Edit dialog (basic, academic, parents, address, medical, transport, fee, docs); extended_profile JSON on students. |
| 2026-10-03 | Staff students | Per-row Edit: profile fields + roll number; enrollment roll sync API. |
| 2026-10-03 | Admin settings | Admission number series: prefix, suffix, padding, next number, auto-generate on add student. |
| 2026-10-03 | Staff students | Class-first roster on `/staff/students`; add student per selected class; `?classId=` from Classes. |
| 2026-10-03 | Staff classes | Attendance + homework on `/staff/classes` per selected class; shared date; homework nav deep-link. |
| 2026-10-03 | All | Added **Screens by role** — sidebar vs URL-only routes; student/parent status. |
| 2026-10-03 | All | Initial `bussines.md` — screen catalog + rules from current product. |
| 2026-12-07 | Setup wizard | First sign-in shows "Welcome!" instead of "Welcome back!"; onboarding complete check determines message. |
| 2026-12-07 | Setup wizard | "Add suggested" button adds only shown grades (max 12) instead of all 14; button shows count. |
| 2026-12-07 | Setup wizard | New classes get subjects assigned from selected reference values; owner confirms with toast showing count. |
| 2026-12-07 | Setup wizard | Done screen says "Add more classes" (not "Next, add classes") since at least one class exists. |
| 2026-12-07 | Setup wizard | Department asked once in Staff step only; removed from Teaching setup group. |
| 2026-12-07 | Admin classes | Class cards show one label: "Class teacher" (school) or "Mentor" (college); removed schedule/assistant fields from summary. |
| 2026-12-07 | Admin classes | Standardized empty values to "Not assigned" (was inconsistent "Not set"/"Not assigned"/"Not Assigned"). |
| 2026-12-07 | Admin classes | Student count shows "X enrolled / Y seats" format for clear capacity visibility. |
| 2026-12-07 | Bell schedule | Defaults to first real grade (skips LKG/UKG/Pre-K) on initial load. |
| 2026-12-07 | Admin homework | Added hint "Teachers add homework from their portal" for clarity on homework workflow. |
| 2026-12-07 | Dates | Added `formatDateIndia` utility for consistent '07 Dec 2026' format across user-facing dates. |
| 2026-12-07 | Dates | Applied India date format to onboarding term dates, homework due dates, and notice calendar dates. |
| 2026-09-19 | Admin schedule | Replacement: teacher first, then subject; hide card after assign. |
| 2026-09-19 | Staff schedule | Show substitutes with clear **Substitute** marking. |
| 2026-09-19 | DB | `staff_replacements.subject_id`, `subject` columns required for replacements API. |
