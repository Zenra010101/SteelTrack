import { useState, useEffect, useMemo } from 'react';
import {
  Plus,
  Search,
  Phone,
  X,
  CreditCard,
  Edit3,
  Building2,
  Filter,
  ChevronLeft,
  ChevronRight,
  ChevronsLeft,
  ChevronsRight,
  Loader2,
} from 'lucide-react';
import { BranchLocation } from '../types/auth';
import type { CustomerMaster } from '../types/suppliers';
import {
  fetchCustomers,
  fetchCustomerPaymentTerms,
  createCustomer,
  updateCustomer,
  type PaymentTermOption,
} from '../services/api';
import { TableExportButtons } from './TableExportButtons';
import { formatPHP } from '../utils/currency';

export function CustomerManagementView() {
  const [customers, setCustomers] = useState<CustomerMaster[]>([]);
  const [paymentTermsOptions, setPaymentTermsOptions] = useState<PaymentTermOption[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [search, setSearch] = useState<string>('');
  const [statusFilter, setStatusFilter] = useState<string>('All');

  // Register Customer Modal State
  const [isAddModalOpen, setIsAddModalOpen] = useState<boolean>(false);
  const [customerName, setCustomerName] = useState<string>('');
  const [companyName, setCompanyName] = useState<string>('');
  const [tin, setTin] = useState<string>('');
  const [address, setAddress] = useState<string>('');
  const [contactPerson, setContactPerson] = useState<string>('');
  const [contactPhone, setContactPhone] = useState<string>('');
  const [contactEmail, setContactEmail] = useState<string>('');
  const [creditLimit, setCreditLimit] = useState<string>('3000000');
  const [branch, setBranch] = useState<BranchLocation>(BranchLocation.Davao);

  // Edit Customer & Credit Limit Modal State (Owner Feature)
  const [editingCreditCustomer, setEditingCreditCustomer] = useState<CustomerMaster | null>(null);
  const [editName, setEditName] = useState<string>('');
  const [editPhone, setEditPhone] = useState<string>('');
  const [editEmail, setEditEmail] = useState<string>('');
  const [editAddress, setEditAddress] = useState<string>('');
  const [editNotes, setEditNotes] = useState<string>('');
  const [editEnableCredit, setEditEnableCredit] = useState<boolean>(true);
  const [newCreditLimitPHP, setNewCreditLimitPHP] = useState<string>('');
  const [editPaymentTerms, setEditPaymentTerms] = useState<number>(2);
  const [editCustomPaymentTerms, setEditCustomPaymentTerms] = useState<string>('');
  const [editDueDays, setEditDueDays] = useState<string>('30');
  const [editAllowCheque, setEditAllowCheque] = useState<boolean>(true);
  const [editIsBlocked, setEditIsBlocked] = useState<boolean>(false);
  const [editIsBlacklisted, setEditIsBlacklisted] = useState<boolean>(false);
  const [editIsSaving, setEditIsSaving] = useState<boolean>(false);
  const [editErrorMsg, setEditErrorMsg] = useState<string>('');

  const loadData = async () => {
    setLoading(true);
    try {
      const [list, terms] = await Promise.all([
        fetchCustomers(),
        fetchCustomerPaymentTerms(),
      ]);
      setCustomers(list);
      setPaymentTermsOptions(terms);
    } catch (err) {
      console.error('Failed to load customers:', err);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const handleRegisterCustomer = async (e: React.FormEvent) => {
    e.preventDefault();
    const newCust: Partial<CustomerMaster> = {
      customerCode: `CUST-${branch.substring(0, 3).toUpperCase()}-${Math.floor(100 + Math.random() * 900)}`,
      customerName,
      companyName: companyName || customerName,
      tin: tin || '000-000-000-000',
      address: address || 'Regional Commercial District',
      contactPerson,
      contactPhone,
      contactEmail,
      creditLimitPHP: parseFloat(creditLimit) || 1000000,
      termsDays: 30,
      status: 'Active',
      assignedBranch: branch,
    };

    await createCustomer(newCust);
    setIsAddModalOpen(false);
    setCustomerName('');
    setCompanyName('');
    setTin('');
    setContactPerson('');
    setContactPhone('');
    setContactEmail('');
    await loadData();
  };

  const handleOpenEditCredit = (c: CustomerMaster) => {
    setEditingCreditCustomer(c);
    setEditName(c.customerName || '');
    setEditPhone(c.contactPhone === '-' ? '' : c.contactPhone || '');
    setEditEmail(c.contactEmail === '-' ? '' : c.contactEmail || '');
    setEditAddress(c.address || '');
    setEditNotes(c.notes || '');
    setEditEnableCredit(Boolean(c.enableCredit));
    setNewCreditLimitPHP(String(c.creditLimitPHP ?? 0));
    setEditPaymentTerms(c.paymentTerms ?? 2);
    setEditCustomPaymentTerms(c.customPaymentTerms || '');
    setEditDueDays(String(c.dueDays ?? c.termsDays ?? 30));
    setEditAllowCheque(Boolean(c.allowCheque ?? true));
    setEditIsBlocked(Boolean(c.isBlocked));
    setEditIsBlacklisted(Boolean(c.isBlacklisted));
    setEditErrorMsg('');
  };

  const handleSaveCreditLimit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!editingCreditCustomer || editIsSaving) return;

    const limitNum = editEnableCredit ? parseFloat(newCreditLimitPHP) : 0;
    if (editEnableCredit && (isNaN(limitNum) || limitNum < 0)) {
      setEditErrorMsg('Please enter a valid non-negative credit limit.');
      return;
    }

    setEditIsSaving(true);
    setEditErrorMsg('');
    try {
      await updateCustomer(editingCreditCustomer.id, {
        name: editName.trim() || editingCreditCustomer.customerName,
        phone: editPhone.trim() || undefined,
        email: editEmail.trim() || undefined,
        address: editAddress.trim() || undefined,
        notes: editNotes.trim() || undefined,
        customerType: editEnableCredit ? 1 : 0,
        enableCredit: editEnableCredit,
        creditLimit: editEnableCredit ? limitNum : 0,
        paymentTerms: editPaymentTerms,
        dueDays: Math.max(0, parseInt(editDueDays, 10) || 0),
        customPaymentTerms: editPaymentTerms === 5 ? (editCustomPaymentTerms.trim() || undefined) : undefined,
        allowCheque: editAllowCheque,
        isActive: !editIsBlocked && !editIsBlacklisted && (editingCreditCustomer.isActive ?? true),
        isBlocked: editIsBlocked,
        isBlacklisted: editIsBlacklisted,
      });
      setEditingCreditCustomer(null);
      await loadData();
    } catch (err: any) {
      setEditErrorMsg(err?.message || 'Failed to update customer credit limit.');
    } finally {
      setEditIsSaving(false);
    }
  };

  const filteredCustomers = useMemo(() => {
    const q = search.toLowerCase();
    return customers.filter((c) => {
      const matchesSearch =
        c.customerName.toLowerCase().includes(q) ||
        c.companyName.toLowerCase().includes(q) ||
        c.tin.includes(search) ||
        c.customerCode.toLowerCase().includes(q) ||
        c.contactPerson.toLowerCase().includes(q);

      if (!matchesSearch) return false;
      if (statusFilter !== 'All' && c.status !== statusFilter) return false;
      return true;
    });
  }, [customers, search, statusFilter]);

  // Pagination state
  const [currentPage, setCurrentPage] = useState<number>(1);
  const [pageSize, setPageSize] = useState<number>(25);

  const totalItems = filteredCustomers.length;
  const totalPages = Math.max(1, Math.ceil(totalItems / pageSize));
  const safePage = Math.min(currentPage, totalPages);
  const pagedCustomers = useMemo(() => {
    const start = (safePage - 1) * pageSize;
    return filteredCustomers.slice(start, start + pageSize);
  }, [filteredCustomers, safePage, pageSize]);

  return (
    <div className="view-container">
      {/* HEADER */}
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1.5rem' }}>
        <div>
          <h2 style={{ color: '#000000', fontSize: '1.5rem', fontWeight: 700, margin: 0 }}>
            Customer Master Directory & Credit Control
          </h2>
          <p style={{ color: '#000000', fontSize: '0.9rem', margin: '0.25rem 0 0 0' }}>
            Manage corporate client accounts, adjust owner-authorized credit limits, and control active/blocked standing.
          </p>
        </div>

        <button className="btn-primary" onClick={() => setIsAddModalOpen(true)}>
          <Plus size={18} /> Register New Customer
        </button>
      </div>

      {/* FILTER & SEARCH CONTROLS */}
      <div className="controls-bar" style={{ display: 'flex', justifyContent: 'space-between', marginBottom: '1rem', gap: '1rem' }}>
        <div className="search-box" style={{ maxWidth: '420px', flex: 1 }}>
          <Search size={18} style={{ color: '#000000' }} />
          <input
            type="text"
            placeholder="Search customer code, company, contact, or TIN..."
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setCurrentPage(1);
            }}
            style={{ color: '#000000' }}
          />
        </div>

        <div className="filter-group" style={{ display: 'flex', alignItems: 'center', gap: '0.6rem', flexWrap: 'wrap' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: '0.35rem', color: '#000000', fontSize: '0.85rem', fontWeight: 600 }}>
            <Filter size={16} /> Status:
          </div>
          <select
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value);
              setCurrentPage(1);
            }}
            style={{ color: '#000000' }}
          >
            <option value="All">All Customer Accounts</option>
            <option value="Active">Active Accounts</option>
            <option value="On Hold">On Hold / Disabled</option>
            <option value="Blocked">Credit Blocked</option>
          </select>

          <TableExportButtons
            filename="SteelTrack_Customers_Directory"
            title="Customer Master Accounts & Credit Directory"
            headers={['Customer Code', 'Customer Name', 'Company', 'TIN', 'Contact Person', 'Phone', 'Branch', 'Credit Limit (PHP)', 'Status']}
            rows={filteredCustomers.map((c) => [
              c.customerCode,
              c.customerName,
              c.companyName,
              c.tin,
              c.contactPerson,
              c.contactPhone,
              c.assignedBranch,
              formatPHP(c.creditLimitPHP),
              c.status,
            ])}
          />
        </div>
      </div>

      {/* CUSTOMER TABLE WITH WHITE BACKGROUND */}
      <div style={{ background: '#FFFFFF', color: '#000000', borderRadius: '8px', border: '1px solid #CBD5E1', overflow: 'hidden', boxShadow: '0 2px 4px rgba(0,0,0,0.05)' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse', textAlign: 'left' }}>
          <thead>
            <tr style={{ background: '#F8FAFC', color: '#000000', fontSize: '0.8rem', textTransform: 'uppercase', letterSpacing: '0.05em', borderBottom: '1px solid #CBD5E1' }}>
              <th style={{ padding: '0.75rem 1rem', color: '#000000' }}>Customer Code & Name</th>
              <th style={{ padding: '0.75rem 1rem', color: '#000000' }}>Primary Contact & TIN</th>
              <th style={{ padding: '0.75rem 1rem', color: '#000000' }}>Assigned Branch</th>
              <th style={{ padding: '0.75rem 1rem', color: '#000000' }}>Credit Limit</th>
              <th style={{ padding: '0.75rem 1rem', color: '#000000' }}>Credit Status</th>
              <th style={{ padding: '0.75rem 1rem', textAlign: 'right', color: '#000000' }}>Actions</th>
            </tr>
          </thead>
          <tbody>
            {loading ? (
              <tr>
                <td colSpan={6} style={{ padding: '2.5rem', textAlign: 'center', color: '#000000' }}>
                  <div style={{ display: 'inline-flex', alignItems: 'center', gap: '0.5rem' }}>
                    <Loader2 size={18} className="spin" style={{ color: '#0284C7' }} /> Loading Customer Directory...
                  </div>
                </td>
              </tr>
            ) : pagedCustomers.length === 0 ? (
              <tr>
                <td colSpan={6} style={{ padding: '2rem', textAlign: 'center', color: '#000000' }}>
                  No customer records found matching filter.
                </td>
              </tr>
            ) : (
              pagedCustomers.map((c) => (
                <tr key={c.id} style={{ borderBottom: '1px solid #E2E8F0', color: '#000000', fontSize: '0.9rem', background: '#FFFFFF' }}>
                  <td style={{ padding: '0.85rem 1rem' }}>
                    <div style={{ fontWeight: 700, color: '#0284C7', fontFamily: 'monospace' }}>{c.customerCode}</div>
                    <div style={{ color: '#000000', fontWeight: 600 }}>{c.customerName}</div>
                    <div style={{ color: '#000000', fontSize: '0.75rem', display: 'flex', alignItems: 'center', gap: '0.25rem' }}>
                      <Building2 size={12} style={{ color: '#000000' }} /> {c.companyName}
                    </div>
                  </td>

                  <td style={{ padding: '0.85rem 1rem' }}>
                    <div style={{ fontWeight: 600, color: '#000000' }}>{c.contactPerson}</div>
                    <div style={{ color: '#000000', fontSize: '0.75rem', display: 'flex', gap: '0.5rem' }}>
                      <span><Phone size={12} style={{ color: '#0284C7' }} /> {c.contactPhone}</span>
                    </div>
                    <div style={{ color: '#000000', fontSize: '0.75rem' }}>TIN: {c.tin}</div>
                  </td>

                  <td style={{ padding: '0.85rem 1rem' }}>
                    <span className="branch-tag highlight">{c.assignedBranch}</span>
                  </td>

                  <td style={{ padding: '0.85rem 1rem' }}>
                    <div style={{ fontWeight: 700, color: '#059669', fontSize: '0.95rem' }}>
                      {formatPHP(c.creditLimitPHP)}
                    </div>
                    <div style={{ fontSize: '0.75rem', color: '#000000' }}>
                      Terms: {c.termsDays} Days
                    </div>
                  </td>

                  {/* CREDIT STATUS (BOUND DIRECTLY TO EnableCredit & BLACKLIST) */}
                  <td style={{ padding: '0.85rem 1rem' }}>
                    <div style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', flexWrap: 'wrap' }}>
                      <span
                        style={{
                          display: 'inline-flex',
                          alignItems: 'center',
                          padding: '0.28rem 0.65rem',
                          borderRadius: '999px',
                          fontSize: '0.78rem',
                          fontWeight: 700,
                          background: c.enableCredit && !c.isBlacklisted ? '#ECFDF5' : '#F1F5F9',
                          color: c.enableCredit && !c.isBlacklisted ? '#047857' : '#475569',
                          border: `1px solid ${c.enableCredit && !c.isBlacklisted ? '#A7F3D0' : '#CBD5E1'}`,
                        }}
                      >
                        {c.enableCredit && !c.isBlacklisted ? 'Enabled' : 'Disabled'}
                      </span>
                      {c.isBlacklisted && (
                        <span
                          style={{
                            display: 'inline-flex',
                            alignItems: 'center',
                            padding: '0.22rem 0.55rem',
                            borderRadius: '999px',
                            fontSize: '0.72rem',
                            fontWeight: 700,
                            background: '#FEF2F2',
                            color: '#DC2626',
                            border: '1px solid #FECACA',
                          }}
                        >
                          Blacklisted
                        </span>
                      )}
                    </div>
                  </td>

                  {/* ACTIONS: OWNER EDIT CREDIT LIMIT */}
                  <td style={{ padding: '0.85rem 1rem', textAlign: 'right' }}>
                    <button
                      className="btn-secondary"
                      style={{ padding: '0.35rem 0.65rem', fontSize: '0.8rem', display: 'inline-flex', alignItems: 'center', gap: '0.3rem' }}
                      onClick={() => handleOpenEditCredit(c)}
                      title="Adjust Credit Limit (Owner Authorized)"
                    >
                      <Edit3 size={13} /> Edit Credit Limit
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
            Showing {totalItems === 0 ? 0 : (safePage - 1) * pageSize + 1} to {Math.min(safePage * pageSize, totalItems)} of {totalItems} customers
          </div>

          <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
            <div style={{ display: 'flex', alignItems: 'center', gap: '0.25rem', marginRight: '0.5rem' }}>
              <span style={{ color: '#000000' }}>Rows:</span>
              <select
                value={pageSize}
                onChange={(e) => {
                  setPageSize(Number(e.target.value));
                  setCurrentPage(1);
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
                <option value={10}>10</option>
                <option value={25}>25</option>
                <option value={50}>50</option>
                <option value={100}>100</option>
              </select>
            </div>

            <button
              type="button"
              className="btn-secondary"
              disabled={safePage <= 1}
              onClick={() => setCurrentPage(1)}
              style={{ padding: '0.3rem 0.5rem', opacity: safePage <= 1 ? 0.5 : 1 }}
              title="First page"
            >
              <ChevronsLeft size={14} />
            </button>
            <button
              type="button"
              className="btn-secondary"
              disabled={safePage <= 1}
              onClick={() => setCurrentPage((p) => Math.max(1, p - 1))}
              style={{ padding: '0.3rem 0.5rem', opacity: safePage <= 1 ? 0.5 : 1 }}
              title="Previous page"
            >
              <ChevronLeft size={14} />
            </button>
            <span style={{ fontWeight: 600, color: '#000000', padding: '0 0.35rem' }}>
              Page {safePage} of {totalPages}
            </span>
            <button
              type="button"
              className="btn-secondary"
              disabled={safePage >= totalPages}
              onClick={() => setCurrentPage((p) => Math.min(totalPages, p + 1))}
              style={{ padding: '0.3rem 0.5rem', opacity: safePage >= totalPages ? 0.5 : 1 }}
              title="Next page"
            >
              <ChevronRight size={14} />
            </button>
            <button
              type="button"
              className="btn-secondary"
              disabled={safePage >= totalPages}
              onClick={() => setCurrentPage(totalPages)}
              style={{ padding: '0.3rem 0.5rem', opacity: safePage >= totalPages ? 0.5 : 1 }}
              title="Last page"
            >
              <ChevronsRight size={14} />
            </button>
          </div>
        </div>
      </div>

      {/* OWNER EDIT CUSTOMER & CREDIT LIMIT MODAL */}
      {editingCreditCustomer && (
        <div style={{ position: 'fixed', inset: 0, background: 'rgba(0,0,0,0.75)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 1000, padding: '1rem' }}>
          <div style={{ background: '#FFFFFF', color: '#000000', borderRadius: '12px', border: '1px solid #CBD5E1', width: '92%', maxWidth: '580px', maxHeight: '90vh', overflowY: 'auto', padding: '1.5rem', boxShadow: '0 20px 25px -5px rgba(0,0,0,0.2)' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem', borderBottom: '1px solid #E2E8F0', paddingBottom: '0.75rem' }}>
              <div>
                <h3 style={{ margin: 0, fontSize: '1.15rem', fontWeight: 700, display: 'flex', alignItems: 'center', gap: '0.4rem', color: '#000000' }}>
                  <CreditCard size={18} style={{ color: '#0284C7' }} /> Edit Customer & Credit Limit
                </h3>
                <p style={{ margin: '0.2rem 0 0 0', color: '#475569', fontSize: '0.8rem' }}>
                  Code: <strong>{editingCreditCustomer.customerCode}</strong> • Branch: {editingCreditCustomer.assignedBranch}
                </p>
              </div>
              <button onClick={() => setEditingCreditCustomer(null)} style={{ background: 'none', border: 'none', color: '#000000', cursor: 'pointer', padding: '0.25rem' }}>
                <X size={20} />
              </button>
            </div>

            {editIsBlacklisted && (
              <div style={{ background: '#FEF2F2', border: '1px solid #FECACA', color: '#DC2626', padding: '0.65rem 0.85rem', borderRadius: '6px', marginBottom: '1rem', fontSize: '0.82rem', fontWeight: 600 }}>
                This customer is BLACKLISTED. All account and credit input fields are disabled until the blacklist status is removed.
              </div>
            )}

            {editErrorMsg && (
              <div style={{ background: '#FEF2F2', border: '1px solid #FECACA', color: '#DC2626', padding: '0.6rem 0.8rem', borderRadius: '6px', marginBottom: '1rem', fontSize: '0.82rem', fontWeight: 600 }}>
                {editErrorMsg}
              </div>
            )}

            <form onSubmit={handleSaveCreditLimit}>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginBottom: '0.85rem' }}>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>
                    Customer / Company Name <span style={{ color: '#EF4444' }}>*</span>
                  </label>
                  <input
                    type="text"
                    required
                    disabled={editIsBlacklisted}
                    value={editName}
                    onChange={(e) => setEditName(e.target.value)}
                    style={{ width: '100%', background: editIsBlacklisted ? '#F1F5F9' : '#FFFFFF', border: '1px solid #CBD5E1', color: editIsBlacklisted ? '#64748B' : '#000000', padding: '0.5rem', borderRadius: '6px', fontSize: '0.85rem', cursor: editIsBlacklisted ? 'not-allowed' : 'text' }}
                  />
                </div>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>
                    Enable Credit Limit
                  </label>
                  <select
                    disabled={editIsBlacklisted}
                    value={editEnableCredit ? 'true' : 'false'}
                    onChange={(e) => setEditEnableCredit(e.target.value === 'true')}
                    style={{
                      width: '100%',
                      background: editIsBlacklisted ? '#F1F5F9' : editEnableCredit ? '#ECFDF5' : '#FEF2F2',
                      border: `1px solid ${editIsBlacklisted ? '#CBD5E1' : editEnableCredit ? '#10B981' : '#EF4444'}`,
                      color: editIsBlacklisted ? '#64748B' : editEnableCredit ? '#047857' : '#DC2626',
                      padding: '0.5rem',
                      borderRadius: '6px',
                      fontSize: '0.85rem',
                      fontWeight: 700,
                      cursor: editIsBlacklisted ? 'not-allowed' : 'pointer',
                    }}
                  >
                    <option value="true">Enabled</option>
                    <option value="false">Disable</option>
                  </select>
                </div>
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginBottom: '0.85rem' }}>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>
                    Approved Credit Limit (PHP) {editEnableCredit && !editIsBlacklisted && <span style={{ color: '#EF4444' }}>*</span>}
                  </label>
                  <input
                    type="number"
                    min={0}
                    step="1000"
                    required={editEnableCredit && !editIsBlacklisted}
                    disabled={editIsBlacklisted || !editEnableCredit}
                    value={editEnableCredit && !editIsBlacklisted ? newCreditLimitPHP : '0'}
                    onChange={(e) => setNewCreditLimitPHP(e.target.value)}
                    style={{
                      width: '100%',
                      background: editEnableCredit && !editIsBlacklisted ? '#FFFFFF' : '#F1F5F9',
                      border: `1px solid ${editEnableCredit && !editIsBlacklisted ? '#0284C7' : '#CBD5E1'}`,
                      color: editEnableCredit && !editIsBlacklisted ? '#000000' : '#64748B',
                      padding: '0.5rem',
                      borderRadius: '6px',
                      fontSize: '0.95rem',
                      fontWeight: 700,
                      fontFamily: 'monospace',
                      cursor: editEnableCredit && !editIsBlacklisted ? 'text' : 'not-allowed',
                    }}
                  />
                </div>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>
                    Credit Terms (Payment Terms)
                  </label>
                  <select
                    disabled={editIsBlacklisted}
                    value={editPaymentTerms}
                    onChange={(e) => {
                      const val = Number(e.target.value);
                      setEditPaymentTerms(val);
                      const matched = paymentTermsOptions.find((t) => t.value === val);
                      if (matched && val !== 5) {
                        setEditDueDays(String(matched.defaultDueDays));
                      }
                    }}
                    style={{ width: '100%', background: editIsBlacklisted ? '#F1F5F9' : '#FFFFFF', border: '1px solid #CBD5E1', color: editIsBlacklisted ? '#64748B' : '#000000', padding: '0.5rem', borderRadius: '6px', fontSize: '0.85rem', cursor: editIsBlacklisted ? 'not-allowed' : 'pointer' }}
                  >
                    {paymentTermsOptions.map((t) => (
                      <option key={t.value} value={t.value}>
                        {t.label}
                      </option>
                    ))}
                  </select>
                </div>
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: editPaymentTerms === 5 ? '1fr 1fr' : '1fr', gap: '0.75rem', marginBottom: '0.85rem' }}>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>
                    Payment Due Days
                  </label>
                  <input
                    type="number"
                    min={0}
                    disabled={editIsBlacklisted}
                    value={editDueDays}
                    onChange={(e) => setEditDueDays(e.target.value)}
                    style={{ width: '100%', background: editIsBlacklisted ? '#F1F5F9' : '#FFFFFF', border: '1px solid #CBD5E1', color: editIsBlacklisted ? '#64748B' : '#000000', padding: '0.5rem', borderRadius: '6px', fontSize: '0.85rem', cursor: editIsBlacklisted ? 'not-allowed' : 'text' }}
                  />
                </div>
                {editPaymentTerms === 5 && (
                  <div>
                    <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>
                      Custom Payment Terms
                    </label>
                    <input
                      type="text"
                      disabled={editIsBlacklisted}
                      placeholder="e.g. 50% DP, 50% on delivery"
                      value={editCustomPaymentTerms}
                      onChange={(e) => setEditCustomPaymentTerms(e.target.value)}
                      style={{ width: '100%', background: editIsBlacklisted ? '#F1F5F9' : '#FFFFFF', border: '1px solid #CBD5E1', color: editIsBlacklisted ? '#64748B' : '#000000', padding: '0.5rem', borderRadius: '6px', fontSize: '0.85rem', cursor: editIsBlacklisted ? 'not-allowed' : 'text' }}
                    />
                  </div>
                )}
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginBottom: '0.85rem' }}>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>Phone</label>
                  <input
                    type="text"
                    disabled={editIsBlacklisted}
                    value={editPhone}
                    onChange={(e) => setEditPhone(e.target.value)}
                    style={{ width: '100%', background: editIsBlacklisted ? '#F1F5F9' : '#FFFFFF', border: '1px solid #CBD5E1', color: editIsBlacklisted ? '#64748B' : '#000000', padding: '0.5rem', borderRadius: '6px', fontSize: '0.85rem', cursor: editIsBlacklisted ? 'not-allowed' : 'text' }}
                  />
                </div>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>Email</label>
                  <input
                    type="email"
                    disabled={editIsBlacklisted}
                    value={editEmail}
                    onChange={(e) => setEditEmail(e.target.value)}
                    style={{ width: '100%', background: editIsBlacklisted ? '#F1F5F9' : '#FFFFFF', border: '1px solid #CBD5E1', color: editIsBlacklisted ? '#64748B' : '#000000', padding: '0.5rem', borderRadius: '6px', fontSize: '0.85rem', cursor: editIsBlacklisted ? 'not-allowed' : 'text' }}
                  />
                </div>
              </div>

              <div style={{ marginBottom: '0.85rem' }}>
                <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>Business Address</label>
                <input
                  type="text"
                  disabled={editIsBlacklisted}
                  value={editAddress}
                  onChange={(e) => setEditAddress(e.target.value)}
                  style={{ width: '100%', background: editIsBlacklisted ? '#F1F5F9' : '#FFFFFF', border: '1px solid #CBD5E1', color: editIsBlacklisted ? '#64748B' : '#000000', padding: '0.5rem', borderRadius: '6px', fontSize: '0.85rem', cursor: editIsBlacklisted ? 'not-allowed' : 'text' }}
                />
              </div>

              <div style={{ marginBottom: '0.85rem' }}>
                <label style={{ display: 'block', color: '#000000', fontSize: '0.78rem', marginBottom: '0.25rem', fontWeight: 600 }}>Notes / TIN</label>
                <textarea
                  rows={2}
                  disabled={editIsBlacklisted}
                  value={editNotes}
                  onChange={(e) => setEditNotes(e.target.value)}
                  style={{ width: '100%', background: editIsBlacklisted ? '#F1F5F9' : '#FFFFFF', border: '1px solid #CBD5E1', color: editIsBlacklisted ? '#64748B' : '#000000', padding: '0.5rem', borderRadius: '6px', fontSize: '0.85rem', cursor: editIsBlacklisted ? 'not-allowed' : 'text' }}
                />
              </div>

              <div style={{ display: 'flex', gap: '1.25rem', flexWrap: 'wrap', marginBottom: '1.25rem', fontSize: '0.82rem' }}>
                <label style={{ display: 'flex', alignItems: 'center', gap: '0.35rem', cursor: editIsBlacklisted ? 'not-allowed' : 'pointer', color: editIsBlacklisted ? '#64748B' : '#000000' }}>
                  <input type="checkbox" disabled={editIsBlacklisted} checked={editAllowCheque} onChange={(e) => setEditAllowCheque(e.target.checked)} />
                  Allow Cheque / PDC
                </label>
                <label style={{ display: 'flex', alignItems: 'center', gap: '0.35rem', cursor: editIsBlacklisted ? 'not-allowed' : 'pointer', color: editIsBlacklisted ? '#64748B' : '#000000' }}>
                  <input type="checkbox" disabled={editIsBlacklisted} checked={editIsBlocked} onChange={(e) => setEditIsBlocked(e.target.checked)} />
                  Credit Blocked
                </label>
                <label style={{ display: 'flex', alignItems: 'center', gap: '0.35rem', cursor: 'pointer', fontWeight: editIsBlacklisted ? 700 : 400, color: editIsBlacklisted ? '#DC2626' : '#000000' }}>
                  <input type="checkbox" checked={editIsBlacklisted} onChange={(e) => setEditIsBlacklisted(e.target.checked)} />
                  Blacklisted
                </label>
              </div>

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.75rem', borderTop: '1px solid #E2E8F0', paddingTop: '1rem' }}>
                <button type="button" className="btn-secondary" onClick={() => setEditingCreditCustomer(null)}>
                  Cancel
                </button>
                <button type="submit" className="btn-primary" disabled={editIsSaving}>
                  {editIsSaving ? 'Saving...' : 'Save Changes'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* REGISTER CUSTOMER MODAL */}
      {isAddModalOpen && (
        <div style={{ position: 'fixed', inset: 0, background: 'rgba(0,0,0,0.75)', display: 'flex', alignItems: 'center', justifyContent: 'center', zIndex: 1000, padding: '1rem' }}>
          <div style={{ background: '#FFFFFF', color: '#000000', borderRadius: '12px', border: '1px solid #CBD5E1', width: '92%', maxWidth: '540px', padding: '1.5rem', maxHeight: '90vh', overflowY: 'auto', boxShadow: '0 20px 25px -5px rgba(0,0,0,0.2)' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '1rem', borderBottom: '1px solid #E2E8F0', paddingBottom: '0.75rem' }}>
              <h3 style={{ margin: 0, fontSize: '1.15rem', fontWeight: 700, color: '#000000' }}>Register Corporate Customer Account</h3>
              <button onClick={() => setIsAddModalOpen(false)} style={{ background: 'none', border: 'none', color: '#000000', cursor: 'pointer', padding: '0.25rem' }}>
                <X size={20} />
              </button>
            </div>

            <form onSubmit={handleRegisterCustomer}>
              <div style={{ marginBottom: '1rem' }}>
                <label style={{ display: 'block', color: '#000000', fontSize: '0.8rem', marginBottom: '0.25rem', fontWeight: 600 }}>
                  Customer / Trade Name <span style={{ color: '#EF4444' }}>*</span>
                </label>
                <input
                  type="text"
                  required
                  placeholder="e.g. Mindanao Steelworks Corp."
                  value={customerName}
                  onChange={(e) => setCustomerName(e.target.value)}
                  style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.6rem', borderRadius: '6px' }}
                />
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginBottom: '1rem' }}>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.8rem', marginBottom: '0.25rem', fontWeight: 600 }}>Registered Company Name</label>
                  <input
                    type="text"
                    placeholder="e.g. Mindanao Steelworks Corporation"
                    value={companyName}
                    onChange={(e) => setCompanyName(e.target.value)}
                    style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.6rem', borderRadius: '6px' }}
                  />
                </div>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.8rem', marginBottom: '0.25rem', fontWeight: 600 }}>Tax TIN Number</label>
                  <input
                    type="text"
                    placeholder="241-890-112-000"
                    value={tin}
                    onChange={(e) => setTin(e.target.value)}
                    style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.6rem', borderRadius: '6px' }}
                  />
                </div>
              </div>

              <div style={{ marginBottom: '1rem' }}>
                <label style={{ display: 'block', color: '#000000', fontSize: '0.8rem', marginBottom: '0.25rem', fontWeight: 600 }}>Business Address</label>
                <input
                  type="text"
                  placeholder="e.g. Panacan Industrial Estate, Davao City"
                  value={address}
                  onChange={(e) => setAddress(e.target.value)}
                  style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.6rem', borderRadius: '6px' }}
                />
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginBottom: '1rem' }}>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.8rem', marginBottom: '0.25rem', fontWeight: 600 }}>Primary Contact Person</label>
                  <input
                    type="text"
                    placeholder="e.g. Engr. Roberto Dela Cruz"
                    value={contactPerson}
                    onChange={(e) => setContactPerson(e.target.value)}
                    style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.6rem', borderRadius: '6px' }}
                  />
                </div>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.8rem', marginBottom: '0.25rem', fontWeight: 600 }}>Contact Phone</label>
                  <input
                    type="text"
                    placeholder="+63 82 291 4000"
                    value={contactPhone}
                    onChange={(e) => setContactPhone(e.target.value)}
                    style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.6rem', borderRadius: '6px' }}
                  />
                </div>
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginBottom: '1.25rem' }}>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.8rem', marginBottom: '0.25rem', fontWeight: 600 }}>Initial Credit Limit (PHP)</label>
                  <input
                    type="number"
                    step="10000"
                    value={creditLimit}
                    onChange={(e) => setCreditLimit(e.target.value)}
                    style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.6rem', borderRadius: '6px' }}
                  />
                </div>
                <div>
                  <label style={{ display: 'block', color: '#000000', fontSize: '0.8rem', marginBottom: '0.25rem', fontWeight: 600 }}>Assigned Branch</label>
                  <select
                    value={branch}
                    onChange={(e) => setBranch(e.target.value as BranchLocation)}
                    style={{ width: '100%', background: '#FFFFFF', border: '1px solid #CBD5E1', color: '#000000', padding: '0.6rem', borderRadius: '6px' }}
                  >
                    <option value={BranchLocation.Davao}>Davao Branch</option>
                    <option value={BranchLocation.Cagayan}>Cagayan Branch</option>
                    <option value={BranchLocation.Mandaue}>Mandaue Branch</option>
                    <option value={BranchLocation.Cebu}>Cebu Branch</option>
                  </select>
                </div>
              </div>

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.75rem', borderTop: '1px solid #E2E8F0', paddingTop: '1rem' }}>
                <button type="button" className="btn-secondary" onClick={() => setIsAddModalOpen(false)}>
                  Cancel
                </button>
                <button type="submit" className="btn-primary">
                  Save Customer Account
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
