import { useState, useEffect, useMemo } from 'react';
import {
  Lock,
  Building2,
  CheckCircle2,
  X,
  UserPlus,
  ShieldAlert,
  Info,
  ChevronLeft,
  ChevronRight,
  ChevronsLeft,
  ChevronsRight,
  Loader2,
} from 'lucide-react';
import { UserRole, BranchLocation, type UserSession } from '../types/auth';
import {
  fetchStaffUsers,
  createStaffUser,
  toggleStaffUserStatus,
  type StaffUser,
} from '../services/api';

interface SystemManagementViewProps {
  userSession?: UserSession;
}

export function SystemManagementView({ userSession }: SystemManagementViewProps) {
  const isBranchManager = userSession?.role === UserRole.BranchManager;
  const userBranch = (userSession?.branch as BranchLocation) || BranchLocation.Davao;

  // Staff Users State
  const [staffUsers, setStaffUsers] = useState<StaffUser[]>([]);
  const [loadingStaff, setLoadingStaff] = useState(true);
  const [userSuccessMsg, setUserSuccessMsg] = useState('');
  const [userErrorMsg, setUserErrorMsg] = useState('');
  const [isAddUserModalOpen, setIsAddUserModalOpen] = useState(false);
  const [newUserName, setNewUserName] = useState('');
  const [newUserEmail, setNewUserEmail] = useState('');
  const [newUserPassword, setNewUserPassword] = useState('SteelTrack@2026');
  const [newUserRole, setNewUserRole] = useState<UserRole>(UserRole.Cashier);
  const [newUserBranch, setNewUserBranch] = useState<BranchLocation>(userBranch);

  useEffect(() => {
    loadStaffUsers();
  }, []);

  const loadStaffUsers = async () => {
    setLoadingStaff(true);
    try {
      const data = await fetchStaffUsers();
      setStaffUsers(data);
    } finally {
      setLoadingStaff(false);
    }
  };

  const handleOpenAddUserModal = () => {
    setUserErrorMsg('');
    setUserSuccessMsg('');
    setNewUserName('');
    setNewUserEmail('');
    setNewUserPassword('SteelTrack@2026');
    setNewUserRole(UserRole.Cashier);
    setNewUserBranch(isBranchManager ? userBranch : BranchLocation.Davao);
    setIsAddUserModalOpen(true);
  };

  const handleCreateUser = async (e: React.FormEvent) => {
    e.preventDefault();
    setUserErrorMsg('');

    // Strict validation for Branch Manager: must be assigned strictly to their branch
    const effectiveBranch = isBranchManager ? userBranch : (newUserRole === UserRole.Owner ? undefined : newUserBranch);
    const effectiveRole = isBranchManager ? UserRole.Cashier : newUserRole;

    try {
      const created = await createStaffUser({
        fullName: newUserName.trim(),
        email: newUserEmail.trim().toLowerCase(),
        password: newUserPassword,
        roleName: effectiveRole,
        branchName: effectiveBranch,
        isActive: true,
      });

      if (created) {
        setUserSuccessMsg(`Account for "${created.fullName}" created successfully.`);
        setIsAddUserModalOpen(false);
        setNewUserName('');
        setNewUserEmail('');
        await loadStaffUsers();
        setTimeout(() => setUserSuccessMsg(''), 3000);
      }
    } catch (err: any) {
      setUserErrorMsg(err?.message || 'Failed to create user account. Please check permissions.');
    }
  };

  const handleToggleUser = async (userId: string) => {
    await toggleStaffUserStatus(userId);
    await loadStaffUsers();
  };

  // Branch Managers strictly only see staff accounts belonging to their branch
  const displayedStaffUsers = isBranchManager
    ? staffUsers.filter((u) => {
      const b = (u.branchName || '').toLowerCase();
      const mgrB = userBranch.toLowerCase();
      return b.includes(mgrB) || mgrB.includes(b);
    })
    : staffUsers;

  // Staff Users Pagination
  const [staffPage, setStaffPage] = useState<number>(1);
  const [staffPageSize, setStaffPageSize] = useState<number>(10);

  const totalStaffItems = displayedStaffUsers.length;
  const totalStaffPages = Math.max(1, Math.ceil(totalStaffItems / staffPageSize));
  const safeStaffPage = Math.min(Math.max(1, staffPage), totalStaffPages);
  const pagedStaffUsers = useMemo(() => {
    const start = (safeStaffPage - 1) * staffPageSize;
    return displayedStaffUsers.slice(start, start + staffPageSize);
  }, [displayedStaffUsers, safeStaffPage, staffPageSize]);

  return (
    <div className="system-container">
      {/* User Access & Role Scopes Section */}
      <div className="controls-bar" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem' }}>
        <div>
          <div style={{ display: 'flex', alignItems: 'center', gap: '0.45rem', color: '#0284C7', marginBottom: '0.25rem', fontWeight: 600 }}>
            <Lock size={18} /> Role-Based Access Control (RBAC) & Accounts
          </div>
          <h3 style={{ fontSize: '1.25rem', fontWeight: 700, margin: 0 }}>
            {isBranchManager ? `${userBranch} Branch Staff Directory` : 'Staff User Directory & Authorization Control'}
          </h3>
          <p style={{ fontSize: '0.85rem', color: '#000000', margin: '0.25rem 0 0' }}>
            {isBranchManager
              ? `Create and manage operational staff credentials strictly for ${userBranch} Branch.`
              : 'Authorized Owner, Branch Manager, and Cashier operational credentials linked to database.'}
          </p>
        </div>

        <button
          className="btn-primary"
          onClick={handleOpenAddUserModal}
          style={{ display: 'flex', alignItems: 'center', gap: '0.35rem', padding: '0.5rem 0.95rem' }}
        >
          <UserPlus size={16} /> Add Staff Account
        </button>
      </div>

      {userSuccessMsg && (
        <div style={{ background: 'rgba(5, 150, 105, 0.2)', border: '1px solid #059669', color: '#34D399', padding: '0.75rem', borderRadius: '6px', marginBottom: '1rem', fontSize: '0.85rem', display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
          <CheckCircle2 size={16} /> {userSuccessMsg}
        </div>
      )}

      {userErrorMsg && (
        <div style={{ background: 'rgba(220, 38, 38, 0.1)', border: '1px solid #DC2626', color: '#DC2626', padding: '0.75rem', borderRadius: '6px', marginBottom: '1rem', fontSize: '0.85rem', display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
          <ShieldAlert size={16} /> {userErrorMsg}
        </div>
      )}

      <div className="table-container" style={{ marginBottom: '2rem' }}>
        <table>
          <thead>
            <tr>
              <th>Full Legal Name</th>
              <th>Login Email / Username</th>
              <th>System Role</th>
              <th>Assigned Branch Scope</th>
              <th>Status</th>
              <th style={{ textAlign: 'right' }}>Actions</th>
            </tr>
          </thead>
          <tbody>
            {loadingStaff ? (
              <tr>
                <td colSpan={6} style={{ textAlign: 'center', padding: '2rem', color: '#000000' }}>
                  <div style={{ display: 'inline-flex', alignItems: 'center', gap: '0.5rem' }}>
                    <Loader2 size={18} className="animate-spin" /> Loading staff accounts...
                  </div>
                </td>
              </tr>
            ) : displayedStaffUsers.length === 0 ? (
              <tr>
                <td colSpan={6} style={{ textAlign: 'center', padding: '2rem', color: '#000000' }}>
                  No staff users found for this scope. Click <strong>Add Staff Account</strong> to create one.
                </td>
              </tr>
            ) : (
              pagedStaffUsers.map((user) => (
                <tr key={user.id}>
                  <td style={{ fontWeight: 600 }}>{user.fullName}</td>
                  <td style={{ fontFamily: 'JetBrains Mono, monospace', color: '#000000' }}>{user.email}</td>
                  <td>
                    <span className="badge badge-qualitycheck">{user.roleName}</span>
                  </td>
                  <td>
                    <span className="branch-tag highlight">
                      {user.branchName ? `${user.branchName} Branch` : 'All Branches (Enterprise)'}
                    </span>
                  </td>
                  <td>
                    {user.isActive ? (
                      <span style={{ color: '#059669', fontSize: '0.8rem', fontWeight: 600, display: 'inline-flex', alignItems: 'center', gap: '0.25rem' }}>
                        <CheckCircle2 size={13} /> Active
                      </span>
                    ) : (
                      <span style={{ color: '#DC2626', fontSize: '0.8rem', fontWeight: 600, display: 'inline-flex', alignItems: 'center', gap: '0.25rem' }}>
                        <ShieldAlert size={13} /> Suspended
                      </span>
                    )}
                  </td>
                  <td style={{ textAlign: 'right' }}>
                    <button
                      className="btn-secondary"
                      onClick={() => handleToggleUser(user.id)}
                      style={{ padding: '0.25rem 0.55rem', fontSize: '0.75rem' }}
                    >
                      {user.isActive ? 'Deactivate' : 'Activate'}
                    </button>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>

        {/* TABLE PAGINATION BAR */}
        <div style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '0.75rem 1rem',
          borderTop: '1px solid #E2E8F0',
          background: '#F8FAFC',
          fontSize: '0.82rem',
          color: '#000000',
          flexWrap: 'wrap',
          gap: '0.75rem',
        }}>
          <div>
            Showing {totalStaffItems === 0 ? 0 : (safeStaffPage - 1) * staffPageSize + 1} to {Math.min(safeStaffPage * staffPageSize, totalStaffItems)} of {totalStaffItems} staff accounts
          </div>

          <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: '0.25rem', marginRight: '0.5rem' }}>
              <span>Rows:</span>
              <select
                value={staffPageSize}
                onChange={(e) => {
                  setStaffPageSize(Number(e.target.value));
                  setStaffPage(1);
                }}
                style={{
                  padding: '0.2rem 0.4rem',
                  borderRadius: '4px',
                  border: '1px solid #CBD5E1',
                  fontSize: '0.8rem',
                  background: '#FFFFFF',
                  color: '#000000',
                }}
              >
                <option value={5}>5</option>
                <option value={10}>10</option>
                <option value={25}>25</option>
                <option value={50}>50</option>
              </select>
            </div>

            <button
              type="button"
              className="btn-secondary"
              disabled={safeStaffPage <= 1}
              onClick={() => setStaffPage(1)}
              style={{ padding: '0.3rem 0.5rem', opacity: safeStaffPage <= 1 ? 0.5 : 1 }}
              title="First page"
            >
              <ChevronsLeft size={14} />
            </button>
            <button
              type="button"
              className="btn-secondary"
              disabled={safeStaffPage <= 1}
              onClick={() => setStaffPage((p) => Math.max(1, p - 1))}
              style={{ padding: '0.3rem 0.5rem', opacity: safeStaffPage <= 1 ? 0.5 : 1 }}
              title="Previous page"
            >
              <ChevronLeft size={14} />
            </button>
            <span style={{ fontWeight: 600, color: '#000000', padding: '0 0.35rem' }}>
              Page {safeStaffPage} of {totalStaffPages}
            </span>
            <button
              type="button"
              className="btn-secondary"
              disabled={safeStaffPage >= totalStaffPages}
              onClick={() => setStaffPage((p) => Math.min(totalStaffPages, p + 1))}
              style={{ padding: '0.3rem 0.5rem', opacity: safeStaffPage >= totalStaffPages ? 0.5 : 1 }}
              title="Next page"
            >
              <ChevronRight size={14} />
            </button>
            <button
              type="button"
              className="btn-secondary"
              disabled={safeStaffPage >= totalStaffPages}
              onClick={() => setStaffPage(totalStaffPages)}
              style={{ padding: '0.3rem 0.5rem', opacity: safeStaffPage >= totalStaffPages ? 0.5 : 1 }}
              title="Last page"
            >
              <ChevronsRight size={14} />
            </button>
          </div>
        </div>
      </div>

      {/* ADD STAFF ACCOUNT MODAL */}
      {isAddUserModalOpen && (
        <div style={{ position: 'fixed', inset: 0, background: 'rgba(0,0,0,0.8)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 1000 }}>
          <div style={{ background: '#FFFFFF', color: '#000000', borderRadius: '12px', border: '1px solid #CBD5E1', width: '90%', maxWidth: '480px', padding: '1.5rem', boxShadow: '0 20px 25px -5px rgba(0,0,0,0.2)' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1.25rem' }}>
              <h3 style={{ margin: 0, fontSize: '1.15rem', fontWeight: 700, display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                <UserPlus size={18} color="#0284C7" /> Add Staff Account
              </h3>
              <button onClick={() => setIsAddUserModalOpen(false)} style={{ background: 'none', border: 'none', color: '#000000', cursor: 'pointer' }}>
                <X size={20} />
              </button>
            </div>

            {userErrorMsg && (
              <div style={{ background: '#FEF2F2', border: '1px solid #EF4444', color: '#B91C1C', padding: '0.65rem', borderRadius: '6px', marginBottom: '1rem', fontSize: '0.8rem', display: 'flex', alignItems: 'center', gap: '0.4rem' }}>
                <ShieldAlert size={14} /> {userErrorMsg}
              </div>
            )}

            <form onSubmit={handleCreateUser}>
              <div style={{ marginBottom: '0.85rem' }}>
                <label style={{ display: 'block', color: '#000000', fontSize: '0.75rem', marginBottom: '0.25rem', fontWeight: 600 }}>Full Legal Name</label>
                <input
                  type="text"
                  required
                  placeholder="e.g. Gabriel Alcantara"
                  value={newUserName}
                  onChange={(e) => setNewUserName(e.target.value)}
                  style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.55rem', borderRadius: '6px' }}
                />
              </div>

              <div style={{ marginBottom: '0.85rem' }}>
                <label style={{ display: 'block', color: '#000000', fontSize: '0.75rem', marginBottom: '0.25rem', fontWeight: 600 }}>Email</label>
                <input
                  type="email"
                  required
                  placeholder="e.g. g.alcantara@steeltrack.com"
                  value={newUserEmail}
                  onChange={(e) => setNewUserEmail(e.target.value)}
                  style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.55rem', borderRadius: '6px' }}
                />
              </div>

              <div style={{ marginBottom: '0.85rem' }}>
                <label style={{ display: 'block', color: '#000000', fontSize: '0.75rem', marginBottom: '0.25rem', fontWeight: 600 }}>Initial Temporary Password</label>
                <input
                  type="text"
                  required
                  value={newUserPassword}
                  onChange={(e) => setNewUserPassword(e.target.value)}
                  style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.55rem', borderRadius: '6px', fontFamily: 'JetBrains Mono' }}
                />
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginBottom: '1.25rem' }}>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.75rem', marginBottom: '0.25rem', fontWeight: 600 }}>Assigned Role</label>
                  {isBranchManager ? (
                    <div
                      style={{
                        background: '#F1F5F9',
                        border: '1px solid #CBD5E1',
                        color: '#000000',
                        padding: '0.55rem',
                        borderRadius: '6px',
                        fontSize: '0.82rem',
                        fontWeight: 600,
                      }}
                    >
                      Cashier
                    </div>
                  ) : (
                    <select
                      value={newUserRole}
                      onChange={(e) => setNewUserRole(e.target.value as UserRole)}
                      style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.55rem', borderRadius: '6px' }}
                    >
                      <option value={UserRole.Cashier}>Cashier</option>
                      <option value={UserRole.BranchManager}>Branch Manager</option>
                      <option value={UserRole.Owner}>Owner / Executive</option>
                    </select>
                  )}
                </div>

                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.75rem', marginBottom: '0.25rem', fontWeight: 600 }}>
                    Facility Branch {isBranchManager && <span style={{ color: '#0284C7' }}>(Strictly Locked)</span>}
                  </label>
                  {isBranchManager ? (
                    <div
                      style={{
                        background: '#F0F9FF',
                        border: '1px solid #0284C7',
                        color: '#0369A1',
                        padding: '0.55rem',
                        borderRadius: '6px',
                        fontSize: '0.82rem',
                        fontWeight: 700,
                        display: 'flex',
                        alignItems: 'center',
                        gap: '0.35rem',
                      }}
                    >
                      <Building2 size={14} color="#0284C7" /> {userBranch} Branch
                    </div>
                  ) : (
                    <select
                      disabled={newUserRole === UserRole.Owner}
                      value={newUserBranch}
                      onChange={(e) => setNewUserBranch(e.target.value as BranchLocation)}
                      style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.55rem', borderRadius: '6px', opacity: newUserRole === UserRole.Owner ? 0.5 : 1 }}
                    >
                      <option value={BranchLocation.Davao}>Davao Branch</option>
                      <option value={BranchLocation.Cagayan}>Cagayan Branch</option>
                      <option value={BranchLocation.Mandaue}>Mandaue Branch</option>
                      <option value={BranchLocation.Cebu}>Cebu Branch</option>
                    </select>
                  )}
                </div>
              </div>

              {isBranchManager && (
                <div style={{ background: '#F8FAFC', border: '1px solid #E2E8F0', borderRadius: 6, padding: '0.5rem 0.75rem', marginBottom: '1.25rem', fontSize: '0.74rem', color: '#000000', display: 'flex', alignItems: 'center', gap: '0.4rem' }}>
                  <Info size={14} color="#0284C7" />
                  <span>Branch Managers can only create staff users strictly assigned to their own branch ({userBranch}).</span>
                </div>
              )}

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.75rem' }}>
                <button
                  type="button"
                  className="btn-secondary"
                  onClick={() => setIsAddUserModalOpen(false)}
                >
                  Cancel
                </button>
                <button
                  type="submit"
                  className="btn-primary"
                >
                  Create Account
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
