import { useCallback, useEffect, useState } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { parentService } from "@/services/parent.service";
import { readAuthSession } from "@/utils/auth-session";
import { staffService } from "@/services/staff.service";
import { useToast } from "@/hooks/use-toast";

type LinkRow = {
  id: string;
  parentuserid: string;
  parentemail: string;
  status: string;
  relationship: string;
};

type Props = {
  studentId: string;
};

export function ParentStudentLinksPanel({ studentId }: Props) {
  const { toast } = useToast();
  const [links, setLinks] = useState<LinkRow[]>([]);
  const [email, setEmail] = useState("");
  const [name, setName] = useState("");
  const [parentUserId, setParentUserId] = useState("");
  const [loading, setLoading] = useState(false);

  const actorEmail = readAuthSession()?.email ?? "";
  const orgId = readAuthSession()?.organizationId ?? staffService.getOrganizationId();

  const loadLinks = useCallback(async () => {
    if (!studentId || !actorEmail) return;
    try {
      const rows = (await parentService.selectStudentLinks(studentId, actorEmail, orgId)) as LinkRow[];
      setLinks(rows);
    } catch {
      setLinks([]);
    }
  }, [studentId, actorEmail, orgId]);

  useEffect(() => {
    void loadLinks();
  }, [loadLinks]);

  const createParent = async () => {
    setLoading(true);
    try {
      const res = (await parentService.createParentAccount({
        email: email.trim(),
        displayname: name.trim() || email.trim(),
        actoremail: actorEmail,
        organizationid: orgId,
      })) as { parentuserid?: string };
      setParentUserId(String(res.parentuserid ?? ""));
      toast({ title: "Parent account created", description: "Setup email sent if mail is configured. Link this account to the student next." });
    } catch {
      toast({ title: "Could not create parent", variant: "destructive" });
    } finally {
      setLoading(false);
    }
  };

  const linkParent = async () => {
    if (!parentUserId.trim()) {
      toast({ title: "Create or enter parent user id", variant: "destructive" });
      return;
    }
    setLoading(true);
    try {
      await parentService.saveStudentLink({
        parentuserid: parentUserId.trim(),
        studentid: studentId,
        relationship: "guardian",
        isprimary: links.length === 0,
        actoremail: actorEmail,
        organizationid: orgId,
      });
      toast({ title: "Linked", description: "Parent can sign in after setting password." });
      await loadLinks();
    } catch {
      toast({ title: "Link failed", variant: "destructive" });
    } finally {
      setLoading(false);
    }
  };

  const revoke = async (linkid: string) => {
    try {
      await parentService.revokeStudentLink(linkid, actorEmail, orgId);
      await loadLinks();
    } catch {
      toast({ title: "Revoke failed", variant: "destructive" });
    }
  };

  return (
    <Card>
      <CardHeader>
        <CardTitle className="text-base">Parent portal access</CardTitle>
      </CardHeader>
      <CardContent className="space-y-4">
        <p className="text-sm text-muted-foreground">
          Most families use the student sign-in mobile. That one login opens the student app or the guardian view
          for this child. Use this panel only for a separate parent email account that can see more than one child.
        </p>
        <div className="grid gap-2 sm:grid-cols-2">
          <div>
            <Label>Parent email</Label>
            <Input value={email} onChange={(e) => setEmail(e.target.value)} placeholder="parent@email.com" />
          </div>
          <div>
            <Label>Display name</Label>
            <Input value={name} onChange={(e) => setName(e.target.value)} placeholder="Optional" />
          </div>
        </div>
        <div className="flex flex-wrap gap-2">
          <Button type="button" variant="outline" disabled={loading} onClick={() => void createParent()}>
            Create parent account
          </Button>
          <Button type="button" disabled={loading} onClick={() => void linkParent()}>
            Link to this student
          </Button>
        </div>
        {parentUserId ? (
          <p className="text-xs text-muted-foreground">Parent user id: {parentUserId}</p>
        ) : null}
        <ul className="space-y-2 text-sm">
          {links.map((l) => (
            <li key={l.id} className="flex items-center justify-between border rounded-md p-2">
              <span>
                {l.parentemail} · {l.status}
              </span>
              {l.status === "active" ? (
                <Button type="button" size="sm" variant="ghost" onClick={() => void revoke(l.id)}>
                  Revoke
                </Button>
              ) : null}
            </li>
          ))}
        </ul>
      </CardContent>
    </Card>
  );
}
