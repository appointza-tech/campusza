import { Toaster } from "@/components/ui/toaster";
import { Toaster as Sonner } from "@/components/ui/sonner";
import { TooltipProvider } from "@/components/ui/tooltip";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { BrowserRouter, Routes, Route, Navigate, Outlet } from "react-router-dom";
import { AdminAcademicYearProvider, useAdminAcademicYear } from "@/contexts/AdminAcademicYearContext";
import { DashboardLayout } from "@/components/dashboard/DashboardLayout";
import { GuestOnly, RequireAuth, AdminSchoolRouteGuard, AdminSettingsRouteGuard } from "@/components/auth/RequireAuth";
import Index from "./pages/Index";
import SignIn from "./pages/SignIn";
import ForgotPasswordPage from "./pages/auth/ForgotPassword";
import ResetPasswordPage from "./pages/auth/ResetPassword";
import SetupPasswordPage from "./pages/auth/SetupPassword";
import ChooseSecretPage from "./pages/auth/ChooseSecret";
import OrganizationSignup from "./pages/OrganizationSignup";
import AdminOnboarding from "./pages/admin/AdminOnboarding";
import AdminDashboard from "./pages/admin/AdminDashboard";
import AdminPlatformSchools from "./pages/admin/AdminPlatformSchools";
import AdminStudents from "./pages/admin/AdminStudents";
import AdminImport from "./pages/admin/AdminImport";
import AdminStudentFees from "./pages/admin/AdminStudentFees";
import AdminStudentDetail from "./pages/admin/AdminStudentDetail";
import AdminStudentPromotion from "./pages/admin/AdminStudentPromotion";
import AdminStaff from "./pages/admin/AdminStaff";
import AdminStaffForm from "./pages/admin/AdminStaffForm";
import AdminClasses from "./pages/admin/AdminClasses";
import AdminSchedule from "./pages/admin/AdminSchedule";
import AdminAttendance from "./pages/admin/AdminAttendance";
import AdminReports from "./pages/admin/AdminReports";
import AdminSettings from "./pages/admin/AdminSettings";
import AdminClassConfig from "./pages/admin/AdminClassConfig";
import AdminCollege from "./pages/admin/AdminCollege";
import AdminSchoolCalendar from "./pages/admin/AdminSchoolCalendar";
import AdminSchoolNotifications from "./pages/admin/AdminSchoolNotifications";
import AdminGradePeriods from "./pages/admin/AdminGradePeriods";
import AdminLeave from "./pages/admin/AdminLeave";
import { useOrgType } from "@/hooks/use-org-type";
import StaffDashboard from "./pages/staff/StaffDashboard";
import StaffClasses from "./pages/staff/StaffClasses";
import StaffAttendance from "./pages/staff/StaffAttendance";
import StaffSchedule from "./pages/staff/StaffSchedule";
import StaffStudents from "./pages/staff/StaffStudents";
import StaffStudentDetail from "./pages/staff/StaffStudentDetail";
import StaffGrades from "./pages/staff/StaffGrades";
import StaffExamMarks from "./pages/staff/StaffExamMarks";
import StaffDocuments from "./pages/staff/StaffDocuments";
import StaffDocumentStudents from "./pages/staff/StaffDocumentStudents";
import StaffHomework from "./pages/staff/StaffHomework";
import StaffNotifications from "./pages/staff/StaffNotifications";
import Profile from "./pages/Profile";
import NotFound from "./pages/NotFound";
import AdminHomework from "./pages/admin/AdminHomework";
import AdminExams from "./pages/admin/AdminExams";
import AdminExamSeriesDetail from "./pages/admin/AdminExamSeriesDetail";
import AdminExamSessionSeating from "./pages/admin/AdminExamSessionSeating";
import AdminExamMarks from "./pages/admin/AdminExamMarks";
import AdminApprovals from "./pages/admin/AdminApprovals";
import StudentHomework from "./pages/student/StudentHomework";
import StudentNotifications from "./pages/student/StudentNotifications";
import StudentTimetable from "./pages/student/StudentTimetable";
import StudentExams from "./pages/student/StudentExams";
import StudentExamResults from "./pages/student/StudentExamResults";
import StudentFees from "./pages/student/StudentFees";
import StudentDashboard from "./pages/student/StudentDashboard";
import ParentDashboard from "./pages/parent/ParentDashboard";
import ParentAttendance from "./pages/parent/ParentAttendance";
import ParentHomework from "./pages/parent/ParentHomework";
import ParentTimetable from "./pages/parent/ParentTimetable";
import ParentExams from "./pages/parent/ParentExams";
import ParentResults from "./pages/parent/ParentResults";
import ParentNotifications from "./pages/parent/ParentNotifications";
import ParentFees from "./pages/parent/ParentFees";
import ParentProfile from "./pages/parent/ParentProfile";

const queryClient = new QueryClient();

const App = () => (
  <QueryClientProvider client={queryClient}>
    <TooltipProvider>
      <Toaster />
      <Sonner />
      <BrowserRouter future={{ v7_startTransition: true, v7_relativeSplatPath: true }}>
        <Routes>
          <Route path="/" element={<Index />} />
          <Route path="/signin" element={<GuestOnly><SignIn /></GuestOnly>} />
          <Route path="/auth/forgot-password" element={<ForgotPasswordPage />} />
          <Route path="/auth/reset-password" element={<ResetPasswordPage />} />
          <Route path="/auth/setup-password" element={<SetupPasswordPage />} />
          <Route path="/auth/choose-secret" element={<ChooseSecretPage />} />
          <Route path="/register" element={<OrganizationSignup />} />
          {/* Admin — nested under /admin so the auth layout always matches */}
          <Route path="/admin" element={<RequireAuth allowedRoles={["admin", "admin_staff"]} />}>
            <Route element={<AdminSchoolRouteGuard />}>
            <Route element={<AcademicYearLayout />}>
            <Route index element={<AdminDashboard />} />
            <Route path="platform" element={<AdminPlatformSchools />} />
            <Route path="onboarding" element={<AdminOnboarding />} />
            <Route path="students" element={<AdminStudents />} />
            <Route path="import" element={<AdminImport />} />
            <Route path="students/:id" element={<AdminStudentDetail />} />
            <Route path="students/:id/:tab" element={<AdminStudentDetail />} />
            <Route path="fees" element={<AdminStudentFees />} />
            <Route path="promotion" element={<AdminStudentPromotion />} />
            <Route path="staff" element={<AdminStaff />} />
            <Route path="staff/new" element={<AdminStaffForm mode="create" />} />
            <Route path="staff/:id/edit" element={<AdminStaffForm mode="edit" />} />
            <Route path="classes" element={<AdminClasses />} />
            <Route path="sections" element={<Navigate to="/admin/classes" replace />} />
            <Route path="subjects" element={<SubjectsRedirect />} />
            <Route path="courses" element={<AdminCollege />} />
            <Route path="admission-batches" element={<AdminCollege />} />
            <Route path="batch-analytics" element={<Navigate to="/admin" replace />} />
            <Route path="academic-progress" element={<AdminCollege />} />
            <Route
              path="terms"
              element={<Navigate to="/admin/settings?tab=references&ref=terms" replace />}
            />
            <Route path="calendar" element={<AdminSchoolCalendar />} />
            <Route path="school-calendar" element={<Navigate to="/admin/calendar" replace />} />
            <Route path="leave" element={<AdminLeave />} />
            <Route path="notifications" element={<AdminSchoolNotifications />} />
            <Route path="schedule" element={<AdminSchedule />} />
            <Route path="bell-schedule" element={<AdminGradePeriods />} />
            <Route path="attendance" element={<AdminAttendance />} />
            <Route path="homework" element={<AdminHomework />} />
            <Route path="exams" element={<AdminExams />} />
            <Route path="exams/:seriesId" element={<AdminExamSeriesDetail />} />
            <Route path="exams/:seriesId/sessions/:sessionId/seating" element={<AdminExamSessionSeating />} />
            <Route
              path="rooms"
              element={<Navigate to="/admin/settings?tab=references&ref=rooms" replace />}
            />
            <Route
              path="exam-rooms"
              element={<Navigate to="/admin/settings?tab=references&ref=rooms" replace />}
            />
            <Route path="exam-marks" element={<AdminExamMarks />} />
            <Route path="approvals" element={<AdminApprovals />} />
            <Route path="class-config" element={<AdminClassConfig />} />
            <Route path="reports" element={<AdminReports />} />
            <Route path="settings" element={<AdminSettingsRouteGuard />}>
              <Route index element={<AdminSettings />} />
            </Route>
            <Route path="profile" element={<Profile />} />
            </Route>
            </Route>
          </Route>
          {/* Staff — nested under /staff */}
          <Route path="/staff" element={<RequireAuth allowedRoles={["staff"]} />}>
            <Route element={<AcademicYearLayout />}>
            <Route index element={<StaffDashboard />} />
            <Route path="classes" element={<StaffClasses />} />
            <Route path="attendance" element={<StaffAttendance />} />
            <Route path="homework" element={<StaffHomework />} />
            <Route path="schedule" element={<StaffSchedule />} />
            <Route path="students" element={<StaffStudents />} />
            <Route path="students/:studentId" element={<StaffStudentDetail />} />
            <Route path="grades" element={<StaffGrades />} />
            <Route path="exam-marks" element={<StaffExamMarks />} />
            <Route path="documents" element={<StaffDocuments />} />
            <Route path="documents/:documentId/students" element={<StaffDocumentStudents />} />
            <Route path="notifications" element={<StaffNotifications />} />
            <Route path="profile" element={<Profile />} />
            </Route>
          </Route>
          {/* Student — nested under /student */}
          <Route path="/student" element={<RequireAuth allowedRoles={["student"]} />}>
            <Route index element={<StudentDashboard />} />
            <Route path="homework" element={<StudentHomework />} />
            <Route path="timetable" element={<StudentTimetable />} />
            <Route path="exams" element={<StudentExams />} />
            <Route path="exam-results" element={<StudentExamResults />} />
            <Route path="fees" element={<StudentFees />} />
            <Route path="notifications" element={<StudentNotifications />} />
            <Route path="profile" element={<Profile />} />
          </Route>
          <Route path="/parent" element={<RequireAuth allowedRoles={["parent", "student"]} />}>
            <Route index element={<ParentDashboard />} />
            <Route path="attendance" element={<ParentAttendance />} />
            <Route path="homework" element={<ParentHomework />} />
            <Route path="schedule" element={<ParentTimetable />} />
            <Route path="timetable" element={<ParentTimetable />} />
            <Route path="exams" element={<ParentExams />} />
            <Route path="results" element={<ParentResults />} />
            <Route path="exam-results" element={<ParentResults />} />
            <Route path="notifications" element={<ParentNotifications />} />
            <Route path="fees" element={<ParentFees />} />
            <Route path="profile" element={<ParentProfile />} />
          </Route>
          <Route path="*" element={<NotFound />} />
        </Routes>
      </BrowserRouter>
    </TooltipProvider>
  </QueryClientProvider>
);

/** Old /admin/subjects link: subjects live on Courses (college) or on each class (school). */
function SubjectsRedirect() {
  const { isCollege, ready } = useOrgType();
  if (!ready) return null;
  return <Navigate to={isCollege ? "/admin/courses" : "/admin/classes"} replace />;
}

function AcademicYearLayout() {
  return (
    <AdminAcademicYearProvider enabled>
      <AdminBootShell />
    </AdminAcademicYearProvider>
  );
}

/** Show the admin shell with skeletons on direct URL before the year list is ready. */
function AdminBootShell() {
  const { ready } = useAdminAcademicYear();
  if (!ready) {
    return (
      <DashboardLayout role="admin" userName="Admin User">
        <div className="space-y-4 p-1" aria-busy="true" aria-label="Loading">
          <div className="h-8 w-48 animate-pulse rounded-md bg-muted" />
          <div className="h-4 w-72 animate-pulse rounded-md bg-muted" />
          <div className="grid gap-3 md:grid-cols-3">
            <div className="h-24 animate-pulse rounded-lg bg-muted" />
            <div className="h-24 animate-pulse rounded-lg bg-muted" />
            <div className="h-24 animate-pulse rounded-lg bg-muted" />
          </div>
          <div className="h-64 animate-pulse rounded-lg bg-muted" />
        </div>
      </DashboardLayout>
    );
  }
  return <Outlet />;
}

export default App;
