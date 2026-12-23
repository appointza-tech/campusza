import { useEffect, useMemo, useState } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useToast } from "@/hooks/use-toast";
import { classService } from "@/services/class.service";
import { readAcademicYearId } from "@/utils/academic-year-session";
import { studentEnrollmentService } from "@/services/student-enrollment.service";
import { staffService } from "@/services/staff.service";
import type { Class } from "@/models/class.model";
import { describeApiError } from "@/utils/api-error";

type Props = {
  studentId: string;
  studentStatus?: string;
  hasCurrentEnrollment: boolean;
  isCollege: boolean;
  onReAdmitted: () => void;
};

function isEligibleStatus(status?: string): boolean {
  const value = (status || "").trim().toLowerCase();
  return value === "transferred" || value === "inactive";
}

export function ReAdmitStudentPanel({
  studentId,
  studentStatus,
  hasCurrentEnrollment,
  isCollege,
  onReAdmitted,
}: Props) {
  const { toast } = useToast();
  const selectedYearId = readAcademicYearId();
  const [classes, setClasses] = useState<Class[]>([]);
  const [classId, setClassId] = useState("");
  const [rollNumber, setRollNumber] = useState("");
  const [notes, setNotes] = useState("");
  const [saving, setSaving] = useState(false);

  const eligible = isEligibleStatus(studentStatus) && !hasCurrentEnrollment;

  useEffect(() => {
    if (!eligible) return;
    let cancelled = false;
    void classService
      .getAll({ listallyears: true })
      .then((rows) => {
        if (cancelled) return;
        const active = rows.filter((c) => c.status !== "inactive" && c.status !== "archived");
        setClasses(active);
      })
      .catch(() => {
        if (!cancelled) setClasses([]);
      });
    return () => {
      cancelled = true;
    };
  }, [eligible]);

  const classOptions = useMemo(() => {
    if (!selectedYearId) return classes;
    const scoped = classes.filter(
      (c) => !c.academicYear || c.academicYear === selectedYearId || c.academicYear.includes(selectedYearId)
    );
    return scoped.length > 0 ? scoped : classes;
  }, [classes, selectedYearId]);

  if (!eligible) return null;

  const handleReAdmit = async () => {
    const target = classOptions.find((c) => c.id === classId);
    if (!target) {
      toast({ title: "Choose a class", variant: "destructive" });
      return;
    }
    setSaving(true);
    try {
      await studentEnrollmentService.reEnrollStudent({
        studentId,
        classId: target.id,
        className: target.name,
        grade: target.grade,
        section: target.section,
        academicYear: target.academicYear || selectedYearId,
        rollNumber: Number(rollNumber) > 0 ? Number(rollNumber) : undefined,
        notes: notes.trim() || undefined,
        reEnrolledBy: staffService.getSessionEmail(),
      });
      toast({
        title: "Student re-admitted",
        description: "The same admission number is kept, and a new current enrollment was created.",
      });
      onReAdmitted();
    } catch (error) {
      toast({
        title: "Could not re-admit",
        description: describeApiError(error),
        variant: "destructive",
      });
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="rounded-lg border border-amber-200 bg-amber-50 p-4 space-y-3">
      <div>
        <p className="font-medium text-amber-950">Re-admit this student</p>
        <p className="text-sm text-amber-900 mt-1">
          This student {studentStatus === "inactive" ? "left school" : "transferred out"} and has no current
          enrollment. Re-admission keeps the same student id and admission number.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        <div>
          <Label>{isCollege ? "Section" : "Class"}</Label>
          <Select value={classId} onValueChange={setClassId}>
            <SelectTrigger>
              <SelectValue placeholder={isCollege ? "Choose section" : "Choose class"} />
            </SelectTrigger>
            <SelectContent>
              {classOptions.map((c) => (
                <SelectItem key={c.id} value={c.id}>
                  {c.name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
        <div>
          <Label>Roll number (optional)</Label>
          <Input
            type="number"
            min={1}
            value={rollNumber}
            onChange={(e) => setRollNumber(e.target.value)}
            placeholder="Next free roll if blank"
          />
        </div>
      </div>
      <div>
        <Label>Notes (optional)</Label>
        <Input value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Re-admission notes" />
      </div>
      <Button type="button" onClick={() => void handleReAdmit()} disabled={saving || !classId}>
        {saving ? "Re-admitting…" : "Re-admit student"}
      </Button>
    </div>
  );
}
