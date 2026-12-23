import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { DashboardLayout } from "@/components/dashboard/DashboardLayout";
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { 
  Users, 
  GraduationCap, 
  Search,
  Plus,
  MoreHorizontal,
  Eye,
  Edit,
  Trash2,
  Mail,
  Phone,
  BookOpen,
  Upload,
} from "lucide-react";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { useToast } from "@/hooks/use-toast";
import { useOrgType } from "@/hooks/use-org-type";
import { studentService } from "@/services/student.service";
import { studentEnrollmentService } from "@/services/student-enrollment.service";
import { pageService, mapReferenceValuesFromPage } from "@/services/page.service";
import type { Student } from "@/models/student.model";
import type { StudentEnrollmentWithProfile } from "@/models/student-enrollment.model";
import type { Class } from "@/models/class.model";
import { ReferenceValueCategory, getReferenceValuesByCategory, resolveReferenceValueId, resolveReferenceValueName, type ReferenceValue } from "@/models/referencevalue.model";
import { classesForInstitution } from "@/services/college.service";
import { admissionNumberService } from "@/services/admission-number.service";
import { defaultAdmissionNumberSettings, type AdmissionNumberSettings } from "@/models/admission-number.model";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { Label } from "@/components/ui/label";
import { studentEditPath } from "@/components/students/student-edit-tabs";
import { useAdminAcademicYear } from "@/contexts/AdminAcademicYearContext";
import { describeApiError } from "@/utils/api-error";
import { formatIndiaDobInput, parseIndiaDob } from "@/utils/date";
import { cn } from "@/lib/utils";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { formatAcademicYear } from "@/utils/academic-year-format";

type StudentTable = {
  id: string;
  studentId: string;
  name: string;
  grade: string;
  email: string;
  phone: string;
  status: string;
  enrollmentId: string;
  classId: string;
  className: string;
  classGrade: string;
  section: string;
  academicYear: string;
  rollNumber?: number;
  firstName: string;
  lastName: string;
  admissionNumber: string;
};

function academicYearsMatch(
  yearA: string | undefined,
  yearB: string | undefined,
  referenceValues: ReferenceValue[]
): boolean {
  const a = yearA?.trim();
  const b = yearB?.trim();
  if (!b || b === "all") return true;
  if (!a) return false;
  if (a === b) return true;
  const nameA =
    resolveReferenceValueName(referenceValues, ReferenceValueCategory.ACADEMIC_YEAR, a) || a;
  const nameB =
    resolveReferenceValueName(referenceValues, ReferenceValueCategory.ACADEMIC_YEAR, b) || b;
  return nameA === nameB;
}

function formatClassLabel(row: StudentTable): string {
  if (row.className?.trim()) return row.className.trim();
  const parts = [row.classGrade, row.section].filter((p) => p?.trim());
  return parts.length ? parts.join("-") : "—";
}

function formatAcademicYearLabel(year: string | undefined, referenceValues: ReferenceValue[]): string {
  const raw = year?.trim();
  if (!raw) return "—";
  return formatAcademicYear(
    resolveReferenceValueName(referenceValues, ReferenceValueCategory.ACADEMIC_YEAR, raw) || raw
  );
}

function mapPageRow(item: Record<string, unknown>): StudentTable {
  return {
    id: String(item.id ?? ""),
    studentId: String(item.studentid ?? ""),
    name: String(item.name ?? ""),
    grade: String(item.grade ?? ""),
    email: String(item.email ?? ""),
    phone: String(item.phone ?? ""),
    status: String(item.status ?? ""),
    enrollmentId: String(item.enrollmentid ?? item.enrollmentId ?? ""),
    classId: String(item.classid ?? item.classId ?? ""),
    className: String(item.classname ?? item.className ?? ""),
    classGrade: String(item.classgrade ?? item.classGrade ?? ""),
    section: String(item.section ?? ""),
    academicYear: String(item.academicyear ?? item.academicYear ?? ""),
    rollNumber: item.rollnumber != null ? Number(item.rollnumber) : undefined,
    firstName: String(item.firstname ?? ""),
    lastName: String(item.lastname ?? ""),
    admissionNumber: String(item.admissionnumber ?? item.studentid ?? ""),
  };
}

function mapEnrollmentToRow(row: StudentEnrollmentWithProfile): StudentTable {
  const gradeLabel = row.className || [row.grade, row.section].filter(Boolean).join("-");
  const displayGrade = row.academicYear ? `${gradeLabel} (${row.academicYear})` : gradeLabel;
  return {
    id: row.studentId,
    studentId: row.admissionNumber || row.studentId,
    name: row.fullName || `${row.firstName} ${row.lastName}`.trim(),
    grade: displayGrade,
    email: row.email,
    phone: row.phone,
    status: row.status || "current",
    enrollmentId: row.enrollmentId,
    classId: row.classId,
    className: row.className,
    classGrade: row.grade,
    section: row.section,
    academicYear: row.academicYear,
    rollNumber: row.rollNumber,
    firstName: row.firstName,
    lastName: row.lastName,
    admissionNumber: row.admissionNumber,
  };
}

const AdminStudents = () => {
  const { toast } = useToast();
  const navigate = useNavigate();
  const { selectedYearId, selectedYearName, ready: yearScopeReady } =
    useAdminAcademicYear();
  const [studentsData, setStudentsData] = useState<StudentTable[]>([]);
  const [searchTerm, setSearchTerm] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [page, setPage] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const pageSize = 50;
  const [filterClassId, setFilterClassId] = useState<string>("all");
  /** Page-local: empty academicyear when true (does not clear sidebar year). */
  const [listAllYears, setListAllYears] = useState(false);
  const [formerStudents, setFormerStudents] = useState<Student[]>([]);
  const [loading, setLoading] = useState(true);
  const [savingStudent, setSavingStudent] = useState(false);
  const [classOptions, setClassOptions] = useState<Class[]>([]);
  const { isCollege, terms: termsMap } = useOrgType();
  const [referenceValues, setReferenceValues] = useState<ReferenceValue[]>([]);
  const [isAddDialogOpen, setIsAddDialogOpen] = useState(false);
  const [addAttempted, setAddAttempted] = useState(false);
  const [isDeleteDialogOpen, setIsDeleteDialogOpen] = useState(false);
  const [selectedStudent, setSelectedStudent] = useState<StudentTable | null>(null);
  const [admissionSettings, setAdmissionSettings] = useState<AdmissionNumberSettings>(defaultAdmissionNumberSettings());

  const [addFormData, setAddFormData] = useState<Partial<Student>>({
    studentId: "",
    firstName: "",
    lastName: "",
    email: "",
    phone: "",
    gender: undefined,
    dateOfBirth: "",
    parentGuardian: {
      name: "",
      relationship: "guardian",
      phone: "",
    },
    classId: "",
    rollNumber: undefined,
    currentAcademicYear: "",
    status: "active",
  });

  const loadStudents = useCallback(async () => {
    if (!yearScopeReady) return;
    if (!listAllYears && !selectedYearId) return;
    setLoading(true);
    try {
      const result = await pageService.getAdminStudentsPage({
        search: appliedSearch,
        classid: filterClassId,
        page,
        pagesize: pageSize,
        academicyear: listAllYears ? "" : selectedYearId,
        listAllYears,
      });
      setTotalCount(Number(result.totalcount ?? 0));
      setStudentsData(
        (Array.isArray(result.rows) ? result.rows : []).map((row) =>
          mapPageRow(row as Record<string, unknown>)
        )
      );
      setClassOptions(
        (Array.isArray(result.classoptions) ? result.classoptions : []).map((row) => {
          const item = row as Record<string, unknown>;
          return {
            id: String(item.id ?? ""),
            name: String(item.name ?? ""),
            grade: String(item.grade ?? ""),
            section: String(item.section ?? ""),
            academicYear: String(item.academicyear ?? ""),
            admissionBatchId: String(item.admissionbatchid ?? ""),
          } as Class;
        })
      );
      setReferenceValues(mapReferenceValuesFromPage(Array.isArray(result.referencevalues) ? result.referencevalues : []) as ReferenceValue[]);
    } catch {
      toast({
        title: "Failed to load students",
        description: "Please try again.",
        variant: "destructive",
      });
    } finally {
      setLoading(false);
    }
  }, [toast, yearScopeReady, appliedSearch, filterClassId, page, selectedYearId, listAllYears]);

  useEffect(() => {
    const query = appliedSearch.trim().toLowerCase();
    if (!query) {
      setFormerStudents([]);
      return;
    }
    let cancelled = false;
    void studentService
      .getAll({ includeInactive: true })
      .then((rows) => {
        if (cancelled) return;
        const matches = rows.filter((student) => {
          const status = String(student.status || "").trim().toLowerCase();
          if (status !== "transferred" && status !== "inactive") return false;
          const haystack = [
            student.fullName,
            student.firstName,
            student.lastName,
            student.studentId,
            student.phone,
            student.email,
          ]
            .filter(Boolean)
            .join(" ")
            .toLowerCase();
          return haystack.includes(query);
        });
        setFormerStudents(matches.slice(0, 10));
      })
      .catch(() => {
        if (!cancelled) setFormerStudents([]);
      });
    return () => {
      cancelled = true;
    };
  }, [appliedSearch]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setAppliedSearch(searchTerm.trim());
      setPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [searchTerm]);

  useEffect(() => {
    setPage(1);
  }, [filterClassId, selectedYearId, listAllYears]);

  // Reset class filter immediately when switching sidebar academic year so a stale class ID is never queried.
  useEffect(() => {
    if (!listAllYears) {
      setFilterClassId("all");
    }
  }, [selectedYearId, listAllYears]);

  useEffect(() => {
    loadStudents();
    admissionNumberService.getSettings().then(setAdmissionSettings).catch(() => undefined);
  }, [loadStudents]);

  useEffect(() => {
    if (!selectedYearId) return;
    setAddFormData((prev) =>
      prev.currentAcademicYear ? prev : { ...prev, currentAcademicYear: selectedYearId }
    );
  }, [selectedYearId]);

  const academicYearOptions = useMemo(
    () => getReferenceValuesByCategory(referenceValues, ReferenceValueCategory.ACADEMIC_YEAR),
    [referenceValues]
  );
  const studentStatusOptions = useMemo(
    () => getReferenceValuesByCategory(referenceValues, ReferenceValueCategory.STUDENT_STATUS),
    [referenceValues]
  );

  const institutionClasses = useMemo(() => {
    const withIds = classOptions.filter((c) => String(c.id || "").trim().length > 0);
    return classesForInstitution(withIds, isCollege);
  }, [classOptions, isCollege]);

  const classesForFilterYear = useMemo(() => {
    if (listAllYears || !selectedYearId) return institutionClasses;
    const matched = institutionClasses.filter((c) => academicYearsMatch(c.academicYear, selectedYearId, referenceValues));
    return isCollege && matched.length === 0 ? institutionClasses : matched;
  }, [institutionClasses, isCollege, listAllYears, selectedYearId, referenceValues]);

  const addFormClassOptions = useMemo(() => {
    const year = addFormData.currentAcademicYear;
    if (!year) return isCollege ? institutionClasses : [];
    const matched = institutionClasses.filter((c) => academicYearsMatch(c.academicYear, year, referenceValues));
    return isCollege && matched.length === 0 ? institutionClasses : matched;
  }, [institutionClasses, isCollege, addFormData.currentAcademicYear, referenceValues]);

  useEffect(() => {
    if (filterClassId === "all") return;
    if (!classesForFilterYear.some((c) => c.id === filterClassId)) {
      setFilterClassId("all");
    }
  }, [selectedYearId, filterClassId, classesForFilterYear]);

  useEffect(() => {
    if (!addFormData.classId || !addFormData.currentAcademicYear) return;
    if (!addFormClassOptions.some((c) => c.id === addFormData.classId)) {
      setAddFormData((prev) => ({ ...prev, classId: "" }));
    }
  }, [addFormData.classId, addFormData.currentAcademicYear, addFormClassOptions]);

  const filteredStudents = studentsData;

  const nextRollForClass = useCallback(
    (classId: string) => {
      const used = studentsData
        .filter((s) => s.classId === classId && Number.isFinite(Number(s.rollNumber)))
        .map((s) => Number(s.rollNumber));
      if (used.length === 0) return 1;
      return Math.max(...used) + 1;
    },
    [studentsData]
  );

  const resetAddForm = useCallback(() => {
    setAddAttempted(false);
    const defaultYear = selectedYearId || (academicYearOptions.length > 0 ? academicYearOptions[0].id : "");
    setAddFormData({
      studentId: "",
      firstName: "",
      lastName: "",
      email: "",
      phone: "",
      gender: undefined,
      dateOfBirth: "",
      parentGuardian: {
        name: "",
        relationship: "guardian",
        phone: "",
      },
      classId: "",
      rollNumber: undefined,
      currentAcademicYear: defaultYear,
      status: "active",
    });
  }, [selectedYearId, academicYearOptions]);

  const handleAddStudent = async () => {
    setAddAttempted(true);
    if (
      !addFormData.firstName ||
      !addFormData.lastName ||
      !addFormData.phone ||
      !addFormData.dateOfBirth ||
      !addFormData.classId ||
      !addFormData.currentAcademicYear ||
      !addFormData.gender
    ) {
      toast({
        title: "Missing fields",
        description: "First name, last name, gender, sign-in mobile, date of birth, class, and academic year are required.",
        variant: "destructive",
      });
      return;
    }

    const dobIso = parseIndiaDob(addFormData.dateOfBirth);
    if (!dobIso) {
      toast({
        title: "Check the date of birth",
        description: "Use dd/mm/yyyy, for example 12/04/2010.",
        variant: "destructive",
      });
      return;
    }

    const selectedClass = classOptions.find((cls) => cls.id === addFormData.classId);
    if (
      selectedClass &&
      !academicYearsMatch(selectedClass.academicYear, addFormData.currentAcademicYear, referenceValues)
    ) {
      toast({
        title: "Class and year mismatch",
        description: "Choose a class that belongs to the selected academic year.",
        variant: "destructive",
      });
      return;
    }
    const academicYearName = resolveReferenceValueName(
      referenceValues,
      ReferenceValueCategory.ACADEMIC_YEAR,
      addFormData.currentAcademicYear
    );
    const statusId = resolveReferenceValueId(
      referenceValues,
      ReferenceValueCategory.STUDENT_STATUS,
      addFormData.status
    );

    const payload: Partial<Student> = {
      ...addFormData,
      dateOfBirth: dobIso,
      fullName: `${addFormData.firstName} ${addFormData.lastName}`.trim(),
      className: selectedClass?.name || "",
      grade: selectedClass?.grade || "",
      section: selectedClass?.section || "",
      admissionDate: new Date().toISOString().split("T")[0],
      currentAcademicYear: academicYearName,
      status: statusId || "active",
    };

    setSavingStudent(true);
    try {
      const created = await studentEnrollmentService.createStudentWithEnrollment({
        student: payload,
        enrollment: {
          academicYear: academicYearName,
          classId: addFormData.classId,
          className: selectedClass?.name,
          grade: selectedClass?.grade,
          section: selectedClass?.section,
          rollNumber:
            addFormData.rollNumber ??
            (addFormData.classId ? nextRollForClass(addFormData.classId) : 1),
          joinedDate: payload.admissionDate,
        },
      });
      toast({
        title: "Student added",
        description: created.loginMobile
          ? `Student and parents sign in with mobile ${created.loginMobile} and date of birth once, then choose a PIN.`
          : `${created.fullName || created.firstName} has been added.`,
      });
      setIsAddDialogOpen(false);
      setAddAttempted(false);
      resetAddForm();
      admissionNumberService.getSettings().then(setAdmissionSettings).catch(() => undefined);
      try {
        await loadStudents();
      } catch {
        /* list refresh is best-effort; create already succeeded */
      }
    } catch (error) {
      toast({
        title: "Couldn't save this student",
        description: describeApiError(error, "Check the class or section and try again."),
        variant: "destructive",
      });
    } finally {
      setSavingStudent(false);
    }
  };

  const openStudentEdit = (student: StudentTable, tab: "overview" | "basic" | "fees" = "overview") => {
    navigate(studentEditPath(student.id, tab));
  };

  const handleDelete = (student: StudentTable) => {
    setSelectedStudent(student);
    setIsDeleteDialogOpen(true);
  };

  const confirmDelete = async () => {
    if (!selectedStudent) return;
    try {
      await studentService.delete(selectedStudent.id);
      setStudentsData((prev) => prev.filter((s) => s.id !== selectedStudent.id));
      toast({
        title: "Student Removed",
        description: `${selectedStudent.name} has been removed.`,
        variant: "destructive",
      });
    } catch {
      toast({ title: "Delete failed", variant: "destructive" });
    } finally {
      setIsDeleteDialogOpen(false);
      setSelectedStudent(null);
    }
  };

  return (
    <DashboardLayout role="admin" userName="Admin User">
      <div className="space-y-6">
        {/* Page header */}
        <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
          <div>
            <h1 className="text-3xl font-display font-bold text-foreground">Students</h1>
            <p className="text-muted-foreground mt-1">
              {listAllYears
                ? "Showing current enrollments across all academic years."
                : selectedYearName
                  ? `Showing students for ${selectedYearName} — change year in the sidebar.`
                  : "Select an academic year in the sidebar."}
            </p>
            <div className="mt-2 flex items-center gap-2 text-sm">
              <Button
                type="button"
                size="sm"
                variant={listAllYears ? "outline" : "secondary"}
                onClick={() => setListAllYears(false)}
              >
                This year
              </Button>
              <Button
                type="button"
                size="sm"
                variant={listAllYears ? "secondary" : "outline"}
                onClick={() => setListAllYears(true)}
              >
                All years
              </Button>
            </div>
          </div>
          <Dialog
            open={isAddDialogOpen}
            onOpenChange={(open) => {
              setIsAddDialogOpen(open);
              if (open) resetAddForm();
            }}
          >
            <div className="flex flex-wrap gap-2">
              <Button variant="outline" asChild>
                <Link to="/admin/import">
                  <Upload className="w-4 h-4 mr-2" />
                  Import students
                </Link>
              </Button>
            <DialogTrigger asChild>
              <Button variant="hero">
                <Plus className="w-4 h-4 mr-2" />
                Add Student
              </Button>
            </DialogTrigger>
            </div>
            <DialogContent className="sm:max-w-[500px]">
              <DialogHeader>
                <DialogTitle>Add New Student</DialogTitle>
                <DialogDescription>
                  Enter the student details below to add a new student to the system.
                </DialogDescription>
              </DialogHeader>
              <div className="grid gap-4 py-4">
                <div className="grid grid-cols-2 gap-4">
                  <div className="space-y-2">
                    <Label htmlFor="firstName">First name *</Label>
                    <Input
                      id="firstName"
                      placeholder="John"
                      className={cn(addAttempted && !addFormData.firstName?.trim() && "border-destructive")}
                      value={addFormData.firstName || ""}
                      onChange={(e) => setAddFormData({ ...addFormData, firstName: e.target.value })}
                    />
                  </div>
                  <div className="space-y-2">
                    <Label htmlFor="lastName">Last name *</Label>
                    <Input
                      id="lastName"
                      placeholder="Smith"
                      className={cn(addAttempted && !addFormData.lastName?.trim() && "border-destructive")}
                      value={addFormData.lastName || ""}
                      onChange={(e) => setAddFormData({ ...addFormData, lastName: e.target.value })}
                    />
                  </div>
                </div>
                <div className="grid grid-cols-2 gap-4">
                  <div className="space-y-2">
                    <Label htmlFor="studentId">Admission No</Label>
                    <Input
                      id="studentId"
                      placeholder={
                        admissionSettings.autoGenerate
                          ? `Auto: ${admissionSettings.preview}`
                          : "Enter admission number"
                      }
                      value={addFormData.studentId || ""}
                      onChange={(e) => setAddFormData({ ...addFormData, studentId: e.target.value })}
                    />
                    {admissionSettings.autoGenerate ? (
                      <p className="text-xs text-muted-foreground">
                        Leave blank to use next number ({admissionSettings.preview})
                      </p>
                    ) : null}
                  </div>
                  <div className="space-y-2">
                    <Label htmlFor="gender">Gender *</Label>
                    <Select
                      value={addFormData.gender || ""}
                      onValueChange={(value) => setAddFormData({ ...addFormData, gender: value as Student["gender"] })}
                    >
                      <SelectTrigger className={cn(addAttempted && !addFormData.gender && "border-destructive")}>
                        <SelectValue placeholder="Select gender" />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="male">Male</SelectItem>
                        <SelectItem value="female">Female</SelectItem>
                        <SelectItem value="other">Other</SelectItem>
                      </SelectContent>
                    </Select>
                  </div>
                </div>
                <div className="space-y-2">
                  <Label htmlFor="email">Email</Label>
                  <Input
                    id="email"
                    type="email"
                    placeholder={termsMap.studentEmailPlaceholder}
                    value={addFormData.email || ""}
                    onChange={(e) => setAddFormData({ ...addFormData, email: e.target.value })}
                  />
                </div>
                <div className="grid grid-cols-2 gap-4">
                  <div className="space-y-2">
                    <Label htmlFor="phone">Sign-in mobile *</Label>
                    <Input
                      id="phone"
                      placeholder="9876543210"
                      className={cn(addAttempted && !addFormData.phone?.trim() && "border-destructive")}
                      value={addFormData.phone || ""}
                      onChange={(e) => setAddFormData({ ...addFormData, phone: e.target.value })}
                    />
                    <p className="text-xs text-muted-foreground">This number is used to sign in. The parent phone is only for calls.</p>
                  </div>
                  <div className="space-y-2">
                    <Label htmlFor="dob">Date of birth (dd/mm/yyyy) *</Label>
                    <Input
                      id="dob"
                      type="text"
                      inputMode="numeric"
                      maxLength={10}
                      placeholder="dd/mm/yyyy"
                      className={cn(addAttempted && (!addFormData.dateOfBirth || !parseIndiaDob(addFormData.dateOfBirth)) && "border-destructive")}
                      value={addFormData.dateOfBirth || ""}
                      onChange={(e) => setAddFormData({ ...addFormData, dateOfBirth: formatIndiaDobInput(e.target.value) })}
                    />
                    <p className="text-xs text-muted-foreground mt-1">Use dd/mm/yyyy (e.g. 05/05/2012)</p>
                  </div>
                </div>
                <div className="grid grid-cols-2 gap-4">
                  <div className="space-y-2">
                    <Label htmlFor="academicYear">Academic year *</Label>
                    <Select
                      value={addFormData.currentAcademicYear || ""}
                      onValueChange={(value) =>
                        setAddFormData({ ...addFormData, currentAcademicYear: value, classId: "" })
                      }
                    >
                      <SelectTrigger className={cn(addAttempted && !addFormData.currentAcademicYear && "border-destructive")}>
                        <SelectValue placeholder="Select academic year" />
                      </SelectTrigger>
                      <SelectContent>
                        {academicYearOptions.length === 0 ? (
                          <SelectItem value="no-years" disabled>
                            No academic years available
                          </SelectItem>
                        ) : (
                          academicYearOptions.map((year) => (
                            <SelectItem key={year.id} value={year.id}>
                              {year.name}
                            </SelectItem>
                          ))
                        )}
                      </SelectContent>
                    </Select>
                  </div>
                  <div className="space-y-2">
                    <Label htmlFor="rollNumber">Roll Number</Label>
                    <Input
                      id="rollNumber"
                      type="number"
                      min="1"
                      placeholder={addFormData.classId ? String(nextRollForClass(addFormData.classId)) : "Pick a class"}
                      value={addFormData.rollNumber ?? ""}
                      onChange={(e) => {
                        const raw = e.target.value;
                        setAddFormData({
                          ...addFormData,
                          rollNumber: raw === "" ? undefined : parseInt(raw, 10) || undefined,
                        });
                      }}
                    />
                  </div>
                </div>
                <div className="space-y-2">
                    <Label htmlFor="classId">{isCollege ? "Programme, batch and section *" : "Class *"}</Label>
                  <Select
                    value={addFormData.classId || ""}
                    onValueChange={(value) =>
                      setAddFormData({
                        ...addFormData,
                        classId: value,
                        rollNumber: nextRollForClass(value),
                      })
                    }
                    disabled={!addFormData.currentAcademicYear}
                  >
                    <SelectTrigger className={cn(addAttempted && !addFormData.classId && "border-destructive")}>
                      <SelectValue
                        placeholder={
                          isCollege
                            ? "Select a section, such as BSC-CS · 2026-29 · Sem 1 · A"
                            : addFormData.currentAcademicYear
                            ? "Select class for this year"
                            : "Select academic year first"
                        }
                      />
                    </SelectTrigger>
                    <SelectContent>
                      {!addFormData.currentAcademicYear ? (
                        <SelectItem value="pick-year" disabled>
                          Select academic year first
                        </SelectItem>
                      ) : addFormClassOptions.length === 0 ? (
                        <SelectItem value="no-classes" disabled>
                          {isCollege ? "Create a programme and section first" : "No classes for this academic year"}
                        </SelectItem>
                      ) : (
                        addFormClassOptions
                          .filter((cls) => String(cls.id || "").trim())
                          .map((cls) => {
                          const yearLabel = formatAcademicYearLabel(cls.academicYear, referenceValues);
                          return (
                            <SelectItem key={cls.id} value={cls.id}>
                              {cls.name}
                              {!isCollege && yearLabel !== "—" ? ` (${yearLabel})` : ""}
                            </SelectItem>
                          );
                        })
                      )}
                    </SelectContent>
                  </Select>
                </div>
                <div className="grid grid-cols-2 gap-4">
                  <div className="space-y-2">
                    <Label htmlFor="guardianName">{isCollege ? "Guardian name" : "Parent/Guardian Name"}</Label>
                    <Input
                      id="guardianName"
                      placeholder={isCollege ? "Guardian name" : "Parent name"}
                      value={addFormData.parentGuardian?.name || ""}
                      onChange={(e) =>
                        setAddFormData({
                          ...addFormData,
                          parentGuardian: {
                            ...addFormData.parentGuardian,
                            name: e.target.value,
                          },
                        })
                      }
                    />
                  </div>
                  <div className="space-y-2">
                    <Label htmlFor="guardianPhone">Parent phone (for calls)</Label>
                    <Input
                      id="guardianPhone"
                      placeholder="+1 234 567 890"
                      value={addFormData.parentGuardian?.phone || ""}
                      onChange={(e) =>
                        setAddFormData({
                          ...addFormData,
                          parentGuardian: {
                            ...addFormData.parentGuardian,
                            phone: e.target.value,
                          },
                        })
                      }
                    />
                  </div>
                </div>
                <div className="rounded-lg border bg-muted/40 p-3 text-sm">
                  <p className="font-medium">How this student signs in</p>
                  <p className="mt-1 text-muted-foreground">
                    Use the sign-in mobile on this form. The first time, the student and parents enter that mobile and the date of birth, then they choose a PIN. The parent phone is not used to sign in.
                  </p>
                </div>
              </div>
              <DialogFooter>
                <Button
                  variant="outline"
                  onClick={() => {
                    setIsAddDialogOpen(false);
                    setAddAttempted(false);
                    resetAddForm();
                  }}
                  disabled={savingStudent}
                >
                  Cancel
                </Button>
                <Button variant="hero" onClick={handleAddStudent} disabled={savingStudent}>
                  {savingStudent ? "Saving…" : "Add Student"}
                </Button>
              </DialogFooter>
            </DialogContent>
          </Dialog>
        </div>

        <div className="space-y-4">
            <Card className="shadow-lg border-border/50">
              <CardContent className="pt-6">
                <div className="flex flex-col sm:flex-row gap-4 flex-wrap">
                  <div className="relative flex-1 min-w-[200px]">
                    <Search className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-muted-foreground" />
                    <Input
                      placeholder={termsMap.searchStudentsPlaceholder}
                      value={searchTerm}
                      onChange={(e) => setSearchTerm(e.target.value)}
                      className="pl-10"
                    />
                  </div>
                  <Select
                    value={filterClassId}
                    onValueChange={setFilterClassId}
                    disabled={!yearScopeReady || (!selectedYearId && classesForFilterYear.length === 0)}
                  >
                    <SelectTrigger className="w-full sm:w-[200px]">
                      <SelectValue placeholder={isCollege ? "Section" : "Class"} />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="all">{isCollege ? "All sections" : "All classes"}</SelectItem>
                      {classesForFilterYear
                        .filter((cls) => String(cls.id || "").trim())
                        .map((cls) => (
                        <SelectItem key={cls.id} value={cls.id}>
                          {cls.name}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>
              </CardContent>
            </Card>

            {formerStudents.length > 0 ? (
              <Card className="shadow-lg border-border/50">
                <CardHeader>
                  <CardTitle className="font-display">Former students</CardTitle>
                  <CardDescription>
                    These students transferred out or left school. Open a record to re-admit them with the same admission number.
                  </CardDescription>
                </CardHeader>
                <CardContent className="space-y-2">
                  {formerStudents.map((student) => (
                    <button
                      key={student.id}
                      type="button"
                      className="flex w-full items-center justify-between rounded-md border px-3 py-2 text-left hover:bg-muted/50"
                      onClick={() => navigate(studentEditPath(student.id, "overview"))}
                    >
                      <span>
                        <span className="font-medium">
                          {student.fullName || `${student.firstName} ${student.lastName}`.trim()}
                        </span>
                        <span className="ml-2 text-sm text-muted-foreground">{student.studentId}</span>
                      </span>
                      <span className="text-xs capitalize text-muted-foreground">{student.status}</span>
                    </button>
                  ))}
                </CardContent>
              </Card>
            ) : null}

            <Card className="shadow-lg border-border/50">
              <CardHeader>
                <CardTitle className="font-display">{loading ? "Students" : `Students (${totalCount})`}</CardTitle>
                <CardDescription>Select a student to open the full edit form</CardDescription>
              </CardHeader>
              <CardContent>
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>Student ID</TableHead>
                      <TableHead>Name</TableHead>
                      <TableHead>Academic year</TableHead>
                      <TableHead>{isCollege ? "Section" : "Class"}</TableHead>
                      <TableHead className="hidden lg:table-cell">Email</TableHead>
                      <TableHead className="hidden lg:table-cell">Phone</TableHead>
                      <TableHead className="hidden lg:table-cell">Status</TableHead>
                      <TableHead className="text-right">Actions</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {loading ? (
                      <TableRow>
                        <TableCell colSpan={8} className="py-6">
                          <div className="space-y-2">
                            <div className="h-8 animate-pulse rounded bg-muted" />
                            <div className="h-8 animate-pulse rounded bg-muted" />
                            <div className="h-8 animate-pulse rounded bg-muted" />
                          </div>
                        </TableCell>
                      </TableRow>
                    ) : filteredStudents.length === 0 ? (
                      <TableRow>
                        <TableCell colSpan={8} className="text-center text-muted-foreground">
                          No students found
                        </TableCell>
                      </TableRow>
                    ) : (
                      filteredStudents.map((student) => (
                        <TableRow
                          key={student.id}
                          className="cursor-pointer hover:bg-muted/50"
                          onClick={() => openStudentEdit(student)}
                        >
                          <TableCell className="font-medium">{student.studentId}</TableCell>
                          <TableCell className="max-w-[200px] truncate font-medium">{student.name}</TableCell>
                          <TableCell className="text-sm whitespace-nowrap">
                            {formatAcademicYearLabel(student.academicYear, referenceValues)}
                          </TableCell>
                          <TableCell className="text-sm">{formatClassLabel(student)}</TableCell>
                          <TableCell className="hidden lg:table-cell">{student.email}</TableCell>
                          <TableCell className="hidden lg:table-cell">{student.phone}</TableCell>
                          <TableCell className="hidden lg:table-cell">
                            <span
                              className={cn(
                                "px-2 py-1 rounded-full text-xs font-medium",
                                student.status === "active"
                                  ? "bg-green-100 text-green-700"
                                  : "bg-muted text-muted-foreground"
                              )}
                            >
                              {student.status}
                            </span>
                          </TableCell>
                          <TableCell className="text-right" onClick={(e) => e.stopPropagation()}>
                            <div className="flex items-center justify-end gap-1">
                              <Button
                                variant="outline"
                                size="sm"
                                className="h-8"
                                onClick={() => openStudentEdit(student)}
                              >
                                <Edit className="w-3.5 h-3.5 mr-1" />
                                Edit
                              </Button>
                              <DropdownMenu>
                                <DropdownMenuTrigger asChild>
                                  <Button variant="ghost" size="sm" className="h-8">
                                    <MoreHorizontal className="w-4 h-4" />
                                  </Button>
                                </DropdownMenuTrigger>
                                <DropdownMenuContent align="end">
                                  <DropdownMenuItem onClick={() => openStudentEdit(student)}>
                                    <Eye className="w-4 h-4 mr-2" />
                                    View Details
                                  </DropdownMenuItem>
                                  <DropdownMenuItem
                                    className="text-destructive"
                                    onClick={() => handleDelete(student)}
                                  >
                                    <Trash2 className="w-4 h-4 mr-2" />
                                    Delete
                                  </DropdownMenuItem>
                                </DropdownMenuContent>
                              </DropdownMenu>
                            </div>
                          </TableCell>
                        </TableRow>
                      ))
                    )}
                  </TableBody>
                </Table>
                <div className="mt-4 flex items-center justify-between gap-3">
                  <p className="text-sm text-muted-foreground">
                    {loading ? "Loading students…" : totalCount === 0 ? "No students in this year" : `Page ${page} of ${Math.max(1, Math.ceil(totalCount / pageSize))}`}
                  </p>
                  <div className="flex gap-2">
                    <Button variant="outline" size="sm" disabled={page <= 1 || loading} onClick={() => setPage((current) => Math.max(1, current - 1))}>
                      Previous
                    </Button>
                    <Button
                      variant="outline"
                      size="sm"
                      disabled={loading || page * pageSize >= totalCount}
                      onClick={() => setPage((current) => current + 1)}
                    >
                      Next
                    </Button>
                  </div>
                </div>
              </CardContent>
            </Card>
        </div>

        {/* Delete Confirmation Dialog */}
        <AlertDialog open={isDeleteDialogOpen} onOpenChange={setIsDeleteDialogOpen}>
          <AlertDialogContent>
            <AlertDialogHeader>
              <AlertDialogTitle>Are you sure?</AlertDialogTitle>
              <AlertDialogDescription>
                This action cannot be undone. This will permanently remove{" "}
                <span className="font-semibold">{selectedStudent?.name}</span> from the student list.
              </AlertDialogDescription>
            </AlertDialogHeader>
            <AlertDialogFooter>
              <AlertDialogCancel>Cancel</AlertDialogCancel>
              <AlertDialogAction
                onClick={confirmDelete}
                className="bg-destructive text-destructive-foreground hover:bg-destructive/90"
              >
                Delete
              </AlertDialogAction>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      </div>
    </DashboardLayout>
  );
};

export default AdminStudents;
