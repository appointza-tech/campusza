import { useCallback, useEffect, useState } from "react";
import { Link, Navigate, useNavigate, useParams } from "react-router-dom";
import { DashboardLayout } from "@/components/dashboard/DashboardLayout";
import { Button } from "@/components/ui/button";
import { ArrowLeft } from "lucide-react";
import {
  StudentEditPanel,
  type StudentEnrollmentContext,
} from "@/components/students/StudentEditDialog";
import {
  isStudentEditTab,
  studentEditPath,
  type StudentEditTab,
} from "@/components/students/student-edit-tabs";
import { studentService } from "@/services/student.service";
import { classDisplayName } from "@/utils/class-label";
import { studentEnrollmentService } from "@/services/student-enrollment.service";

const AdminStudentDetail = () => {
  const { id, tab } = useParams<{ id: string; tab?: string }>();
  const navigate = useNavigate();
  const studentId = id ?? "";
  const [loading, setLoading] = useState(true);
  const [enrollment, setEnrollment] = useState<StudentEnrollmentContext | null>(null);
  const [classLabel, setClassLabel] = useState<string | undefined>();

  const loadEnrollment = useCallback(async (quiet = false) => {
    if (!studentId) return;
    if (!quiet) setLoading(true);
    try {
      let enrollments = await studentEnrollmentService.selectWithProfile({
        studentId,
        isCurrent: true,
        listAllYears: true,
      });
      if (enrollments.length === 0) {
        enrollments = await studentEnrollmentService.selectWithProfile({
          studentId,
          listAllYears: true,
        });
      }
      const current = enrollments.find((e) => e.isCurrent) ?? enrollments[0];
      if (current) {
        setEnrollment({
          enrollmentId: current.enrollmentId,
          academicYear: current.academicYear,
          classId: current.classId,
          className: current.className,
          grade: current.grade,
          section: current.section,
          rollNumber: current.rollNumber,
        });
        setClassLabel(
          classDisplayName({
            className: current.className,
            grade: current.grade,
            section: current.section,
          }) || undefined
        );
      } else {
        const profile = await studentService.getById(studentId);
        setEnrollment({
          enrollmentId: "",
          academicYear: profile.currentAcademicYear || "",
          classId: profile.classId || "",
          className: profile.className || "",
          grade: profile.grade || "",
          section: profile.section || "",
          rollNumber: profile.rollNumber,
        });
        setClassLabel(profile.className || undefined);
      }
    } catch {
      setEnrollment(null);
    } finally {
      setLoading(false);
    }
  }, [studentId]);

  useEffect(() => {
    void loadEnrollment();
  }, [loadEnrollment]);

  if (!studentId) {
    return <Navigate to="/admin/students" replace />;
  }

  if (!tab || !isStudentEditTab(tab)) {
    return <Navigate to={studentEditPath(studentId, "overview")} replace />;
  }

  const activeTab = tab as StudentEditTab;

  const onTabChange = (next: StudentEditTab) => {
    navigate(studentEditPath(studentId, next), { replace: true });
  };

  return (
    <DashboardLayout role="admin" userName="Admin User">
      <div className="space-y-4">
        <Button variant="ghost" className="gap-2 -ml-2" asChild>
          <Link to="/admin/students">
            <ArrowLeft className="w-4 h-4" />
            Back to students
          </Link>
        </Button>

        {loading || !enrollment ? (
          <div className="rounded-xl border border-border/50 bg-card p-12 text-center text-muted-foreground">
            {loading ? "Loading student…" : "Student not found."}
          </div>
        ) : (
          <StudentEditPanel
            open
            onOpenChange={(open) => {
              if (!open) navigate("/admin/students");
            }}
            studentInternalId={studentId}
            enrollment={enrollment}
            classLabel={classLabel}
            activeTab={activeTab}
            onTabChange={onTabChange}
            onSaved={() => void loadEnrollment(true)}
            adminTools
          />
        )}
      </div>
    </DashboardLayout>
  );
};

export default AdminStudentDetail;
