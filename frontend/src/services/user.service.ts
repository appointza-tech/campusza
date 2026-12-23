import apiClient, { ActionRes } from './api.service';
import { User } from '@/models/user.model';

export interface UserLoginReq {
    email: string;
    password: string;
}

export interface UserMobileLoginReq {
    mobile: string;
    /** Date of birth used as password (yyyy-MM-dd). */
    password: string;
    organizationId?: string;
}

export interface UserLoginRes {
    userId: string;
    email: string;
    role: string;
    organizationId: string;
    organizationName: string;
    organizationSlug: string;
    staffId?: string;
    studentId?: string;
    mobile?: string;
    phone?: string;
    displayName?: string;
    className?: string;
    rollNumber?: string;
    photoUrl?: string;
    passwordSetupRequired?: boolean;
    /** Platform super admin — stored as `isfactory` in DB and localStorage. */
    isfactory?: boolean;
    isFactory?: boolean;
    mustChooseSecret?: boolean;
    token?: string;
}

function parseIsFactory(raw: Record<string, unknown>): boolean {
  const v = raw.isfactory ?? raw.isFactory ?? raw.IsFactory;
  return v === true || v === "true" || v === 1 || v === "1";
}

export function mapUserLoginFromApi(raw: Record<string, unknown> | null | undefined): UserLoginRes {
  const item = raw ?? {};
  const isFactory = parseIsFactory(item);
  return {
    userId: String(item.userId ?? item.userid ?? item.user_id ?? ""),
    email: String(item.email ?? item.Email ?? ""),
    role: String(item.role ?? item.Role ?? ""),
    organizationId: String(
      item.organizationId ?? item.organizationid ?? item.organization_id ?? "",
    ),
    organizationName: String(item.organizationName ?? item.organizationname ?? ""),
    organizationSlug: String(item.organizationSlug ?? item.organizationslug ?? ""),
    staffId: String(item.staffId ?? item.staffid ?? ""),
    studentId: String(item.studentId ?? item.studentid ?? ""),
    mobile: String(item.mobile ?? item.Mobile ?? ""),
    phone: String(item.phone ?? item.Phone ?? ""),
    displayName: String(item.displayname ?? item.displayName ?? ""),
    className: String(item.classname ?? item.className ?? ""),
    rollNumber: String(item.rollnumber ?? item.rollNumber ?? ""),
    photoUrl: String(item.photourl ?? item.photoUrl ?? ""),
    passwordSetupRequired: item.passwordsetuprequired === true || item.passwordSetupRequired === true,
    isfactory: isFactory,
    isFactory,
    mustChooseSecret: item.mustchoosesecret === true || item.mustChooseSecret === true,
    token: String(item.token ?? item.Token ?? ""),
  };
}

export interface UserProfileUpdateReq {
    userId: string;
    currentPassword?: string;
    /** Omit or leave unchanged to keep current email. */
    newEmail?: string;
    /** Omit to keep current password. */
    newPassword?: string;
    fullName?: string;
    phone?: string;
    photoUrl?: string;
}

class UserService {
    private static instance: UserService;
    private readonly endpoint = '/user';

    private constructor() { }

    public static getInstance(): UserService {
        if (!UserService.instance) {
            UserService.instance = new UserService();
        }
        return UserService.instance;
    }

    public async search(email?: string, role?: string): Promise<User[]> {
        const response = await apiClient.post<ActionRes<User[]>>(`${this.endpoint}/Select`, {
            item: { email, role, organizationid: 1 }
        });
        return response.data.item;
    }

    public async create(data: Partial<User>): Promise<User> {
        const response = await apiClient.post<ActionRes<User>>(`${this.endpoint}/Save`, { item: data });
        return response.data.item;
    }

    public async update(data: Partial<User>): Promise<User> {
        const response = await apiClient.post<ActionRes<User>>(`${this.endpoint}/Save`, { item: data });
        return response.data.item;
    }

    public async delete(id: string): Promise<boolean> {
        const response = await apiClient.post<ActionRes<boolean>>(`${this.endpoint}/Delete`, {
            item: { id: parseInt(id), organizationid: 1 }
        });
        return response.data.item;
    }

    public async login(data: UserLoginReq): Promise<UserLoginRes> {
        const response = await apiClient.post<ActionRes<Record<string, unknown>>>(`${this.endpoint}/Login`, {
            item: data,
        });
        return mapUserLoginFromApi(response.data.item);
    }

    public async checkMobile(mobile: string, organizationId?: string): Promise<{ status: "none" | "dob_required" | "pin_required" }> {
        const response = await apiClient.post<ActionRes<Record<string, unknown>>>(
            `${this.endpoint}/CheckMobile`,
            {
                item: {
                    mobile,
                    organizationid: organizationId ?? "",
                },
            },
        );
        const rawStatus = String(response.data?.item?.status ?? "none").toLowerCase();
        if (rawStatus === "dob_required" || rawStatus === "pin_required") {
            return { status: rawStatus };
        }
        return { status: "none" };
    }

    public async loginWithMobile(data: UserMobileLoginReq): Promise<UserLoginRes> {
        const response = await apiClient.post<ActionRes<Record<string, unknown>>>(
            `${this.endpoint}/LoginWithMobile`,
            {
                item: {
                    mobile: data.mobile,
                    password: data.password,
                    organizationid: data.organizationId ?? "",
                },
            },
        );
        return mapUserLoginFromApi(response.data.item);
    }

    /** Student changes own PIN. Identity = sign-in mobile + current PIN (no user id is sent). */
    public async changePin(data: { mobile: string; organizationId: string; currentPin: string; newPin: string }): Promise<void> {
        await apiClient.post(`${this.endpoint}/ChangePin`, {
            item: {
                mobile: data.mobile,
                organizationid: data.organizationId,
                currentPin: data.currentPin,
                newPin: data.newPin,
            },
        });
    }

    public async setFamilySecret(userId: string, pin: string, password: string): Promise<void> {
        await apiClient.post(`${this.endpoint}/SetFamilySecret`, { item: { userId, pin, password } });
    }

    public async sendFamilyCode(userId: string): Promise<void> {
        await apiClient.post(`${this.endpoint}/SendFamilyCode`, { item: { userId } });
    }

    public async confirmFamilyCode(userId: string, pin: string): Promise<void> {
        await apiClient.post(`${this.endpoint}/ConfirmFamilyCode`, { item: { userId, pin } });
    }

    public async getSuperAdminFlag(email: string): Promise<boolean> {
        const response = await apiClient.post<ActionRes<Record<string, unknown>>>(
            `${this.endpoint}/GetSuperAdminFlag`,
            { item: { email: email.trim() } },
        );
        const raw = response.data.item ?? {};
        return parseIsFactory(raw as Record<string, unknown>);
    }

    public async updateProfile(data: UserProfileUpdateReq): Promise<UserLoginRes> {
        const response = await apiClient.post<ActionRes<Record<string, unknown>>>(
            `${this.endpoint}/UpdateProfile`,
            {
                item: {
                    userId: data.userId,
                    currentPassword: data.currentPassword ?? "",
                    newEmail: data.newEmail ?? "",
                    newPassword: data.newPassword ?? "",
                    fullName: data.fullName,
                    phone: data.phone,
                    photoUrl: data.photoUrl,
                },
            },
        );
        return mapUserLoginFromApi(response.data.item);
    }
}

export const userService = UserService.getInstance();
