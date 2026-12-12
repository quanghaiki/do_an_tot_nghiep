import { useEffect, useState } from 'react';
import { Plus, Search, Shield, Trash2 } from 'lucide-react';
import { api, formatDate, formatVnd, getErrorMessage } from '../../api/client';
import type { Promotion, User } from '../../types';

export function AdminPromotionsPage() {
  const [promos, setPromos] = useState<Promotion[]>([]);
  const [notice, setNotice] = useState('');
  const [form, setForm] = useState({
    code: '',
    name: '',
    description: '',
    discountType: 'PERCENT' as 'PERCENT' | 'FIXED',
    discountValue: 10,
    maxDiscountAmount: 500000,
    minOrderAmount: 2000000,
    startDate: new Date().toISOString().slice(0, 10),
    endDate: new Date(Date.now() + 60 * 86400000).toISOString().slice(0, 10),
    usageLimit: 100,
    isActive: true,
  });

  const load = async () => {
    const res = await api.get<Promotion[]>('/promotions');
    setPromos(res.data);
  };

  useEffect(() => {
    load();
  }, []);

  const createPromo = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await api.post('/promotions', form);
      setForm({ ...form, code: '', name: '', description: '' });
      setNotice('Đã tạo mã khuyến mãi mới!');
      load();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  const deletePromo = async (id: number) => {
    if (!window.confirm('Xóa mã khuyến mãi này?')) return;
    await api.delete(`/promotions/${id}`);
    load();
  };

  return (
    <div className="space-y-6">
      <h1 className="text-2xl font-extrabold text-slate-900">Quản lý Khuyến mãi</h1>
      {notice && <div className="p-3 rounded-xl bg-sky-50 text-sky-800 text-sm">{notice}</div>}

      <form onSubmit={createPromo} className="bg-white rounded-2xl border border-slate-200 p-5 grid grid-cols-1 md:grid-cols-3 gap-3">
        <input required placeholder="Mã (VD: TET2027)" value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value.toUpperCase() })} className="px-3 py-2 rounded-xl border border-slate-300 text-sm font-mono uppercase" />
        <input required placeholder="Tên chương trình" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} className="px-3 py-2 rounded-xl border border-slate-300 text-sm md:col-span-2" />
        <select value={form.discountType} onChange={(e) => setForm({ ...form, discountType: e.target.value as 'PERCENT' | 'FIXED' })} className="px-3 py-2 rounded-xl border border-slate-300 text-sm">
          <option value="PERCENT">Giảm theo %</option>
          <option value="FIXED">Giảm số tiền cố định (VNĐ)</option>
        </select>
        <input type="number" required placeholder="Giá trị giảm" value={form.discountValue} onChange={(e) => setForm({ ...form, discountValue: Number(e.target.value) })} className="px-3 py-2 rounded-xl border border-slate-300 text-sm" />
        <input type="number" required placeholder="Đơn tối thiểu (VNĐ)" value={form.minOrderAmount} onChange={(e) => setForm({ ...form, minOrderAmount: Number(e.target.value) })} className="px-3 py-2 rounded-xl border border-slate-300 text-sm" />
        <input type="date" value={form.startDate} onChange={(e) => setForm({ ...form, startDate: e.target.value })} className="px-3 py-2 rounded-xl border border-slate-300 text-sm" />
        <input type="date" value={form.endDate} onChange={(e) => setForm({ ...form, endDate: e.target.value })} className="px-3 py-2 rounded-xl border border-slate-300 text-sm" />
        <button type="submit" className="px-4 py-2 rounded-xl bg-sky-600 hover:bg-sky-700 text-white text-sm font-semibold inline-flex items-center justify-center gap-1.5">
          <Plus className="w-4 h-4" /> Thêm khuyến mãi
        </button>
      </form>

      <div className="bg-white rounded-2xl border border-slate-200 overflow-x-auto">
        <table className="w-full text-sm text-left">
          <thead className="bg-slate-50 text-xs text-slate-500 uppercase">
            <tr>
              <th className="px-4 py-3">Mã</th>
              <th className="px-4 py-3">Chương trình</th>
              <th className="px-4 py-3">Mức giảm</th>
              <th className="px-4 py-3">Hiệu lực</th>
              <th className="px-4 py-3">Lượt dùng</th>
              <th className="px-4 py-3 text-right">Xóa</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {promos.map((p) => (
              <tr key={p.id}>
                <td className="px-4 py-3 font-mono font-bold text-amber-700">{p.code}</td>
                <td className="px-4 py-3 font-medium text-slate-900">{p.name}</td>
                <td className="px-4 py-3">{p.discountType === 'PERCENT' ? `${p.discountValue}%` : formatVnd(p.discountValue)}</td>
                <td className="px-4 py-3 text-xs text-slate-500">{formatDate(p.startDate)} – {formatDate(p.endDate)}</td>
                <td className="px-4 py-3">{p.usedCount}/{p.usageLimit}</td>
                <td className="px-4 py-3 text-right">
                  <button onClick={() => deletePromo(p.id)} className="text-rose-600 p-1.5 hover:bg-rose-50 rounded-lg">
                    <Trash2 className="w-4 h-4" />
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export function AdminUsersPage() {
  const [users, setUsers] = useState<User[]>([]);
  const [keyword, setKeyword] = useState('');
  const [notice, setNotice] = useState('');

  const load = async () => {
    const res = await api.get<User[]>('/auth/users', { params: { keyword: keyword || undefined } });
    setUsers(res.data);
  };

  useEffect(() => {
    load();
  }, [keyword]);

  const toggleRoleOrActive = async (u: User, role: 'CUSTOMER' | 'ADMIN', isActive: boolean) => {
    try {
      await api.put(`/auth/users/${u.id}`, { role, isActive });
      setNotice(`Đã cập nhật quyền/trạng thái cho ${u.email}.`);
      load();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  return (
    <div className="space-y-5">
      <div>
        <h1 className="text-2xl font-extrabold text-slate-900">Quản lý Khách hàng &amp; Phân quyền</h1>
        <p className="text-sm text-slate-500">Tổng số {users.length} tài khoản (gồm 50 tài khoản khách hàng thử nghiệm PI 4.2)</p>
      </div>

      <div className="relative max-w-md">
        <Search className="w-4 h-4 text-slate-400 absolute left-3 top-2.5" />
        <input
          value={keyword}
          onChange={(e) => setKeyword(e.target.value)}
          placeholder="Tìm họ tên, email, số điện thoại..."
          className="w-full pl-9 pr-3 py-2 rounded-xl border border-slate-300 bg-white text-sm"
        />
      </div>

      {notice && <div className="p-3 rounded-xl bg-sky-50 text-sky-800 text-sm">{notice}</div>}

      <div className="bg-white rounded-2xl border border-slate-200 overflow-x-auto">
        <table className="w-full text-sm text-left">
          <thead className="bg-slate-50 text-xs text-slate-500 uppercase">
            <tr>
              <th className="px-4 py-3">Họ tên / Email</th>
              <th className="px-4 py-3">SĐT / Địa chỉ</th>
              <th className="px-4 py-3">Vai trò</th>
              <th className="px-4 py-3">Trạng thái</th>
              <th className="px-4 py-3 text-right">Phân quyền</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {users.map((u) => (
              <tr key={u.id}>
                <td className="px-4 py-3">
                  <div className="font-semibold text-slate-900">{u.fullName}</div>
                  <div className="text-xs text-slate-500">{u.email}</div>
                </td>
                <td className="px-4 py-3 text-xs text-slate-600">
                  <div>{u.phone}</div>
                  <div>{u.address || '—'}</div>
                </td>
                <td className="px-4 py-3">
                  <span className={`px-2 py-0.5 rounded-full text-xs font-semibold ${u.role === 'ADMIN' ? 'bg-amber-100 text-amber-800' : 'bg-slate-100 text-slate-700'}`}>
                    {u.role}
                  </span>
                </td>
                <td className="px-4 py-3">
                  <span className={`text-xs font-semibold ${u.isActive ? 'text-emerald-700' : 'text-rose-600'}`}>
                    {u.isActive ? 'Hoạt động' : 'Đã khóa'}
                  </span>
                </td>
                <td className="px-4 py-3 text-right space-x-2">
                  <button
                    onClick={() => toggleRoleOrActive(u, u.role === 'ADMIN' ? 'CUSTOMER' : 'ADMIN', u.isActive)}
                    className="px-2.5 py-1 rounded-lg bg-slate-100 hover:bg-slate-200 text-xs font-semibold inline-flex items-center gap-1"
                  >
                    <Shield className="w-3.5 h-3.5" /> Đổi sang {u.role === 'ADMIN' ? 'CUSTOMER' : 'ADMIN'}
                  </button>
                  <button
                    onClick={() => toggleRoleOrActive(u, u.role, !u.isActive)}
                    className="px-2.5 py-1 rounded-lg bg-rose-50 text-rose-700 text-xs font-semibold"
                  >
                    {u.isActive ? 'Khóa' : 'Mở khóa'}
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
