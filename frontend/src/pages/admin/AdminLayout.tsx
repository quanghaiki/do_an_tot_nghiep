import { Link, Navigate, Outlet, useLocation } from 'react-router-dom';
import { BarChart3, Compass, Map, Tag, Ticket, Users } from 'lucide-react';
import { useAuth } from '../../context/AuthContext';

export function AdminLayout() {
  const { user, loading } = useAuth();
  const { pathname } = useLocation();

  if (loading) return <div className="p-10 text-center text-slate-500">Đang kiểm tra quyền quản trị...</div>;
  if (!user || user.role !== 'ADMIN') return <Navigate to="/login" replace />;

  const navItems = [
    { to: '/admin', label: 'Thống kê báo cáo', icon: BarChart3, exact: true },
    { to: '/admin/tours', label: 'Tour & Lịch khởi hành', icon: Map },
    { to: '/admin/bookings', label: 'Đơn đặt tour & Hoàn tiền', icon: Ticket },
    { to: '/admin/promotions', label: 'Khuyến mãi', icon: Tag },
    { to: '/admin/users', label: 'Khách hàng & Phân quyền', icon: Users },
  ];

  return (
    <div className="max-w-7xl mx-auto px-4 sm:px-6 py-6 grid grid-cols-1 lg:grid-cols-5 gap-6">
      <aside className="lg:col-span-1">
        <div className="bg-white rounded-2xl border border-slate-200 p-4 space-y-1 sticky top-20">
          <div className="px-3 py-2 mb-2 border-b border-slate-100 flex items-center gap-2 font-bold text-slate-900 text-sm">
            <Compass className="w-4 h-4 text-sky-600" /> Quản trị VietTravel
          </div>
          {navItems.map((item) => {
            const active = item.exact ? pathname === item.to : pathname.startsWith(item.to);
            return (
              <Link
                key={item.to}
                to={item.to}
                className={`flex items-center gap-2.5 px-3 py-2.5 rounded-xl text-sm font-medium transition ${
                  active ? 'bg-sky-600 text-white shadow-sm' : 'text-slate-600 hover:bg-slate-100'
                }`}
              >
                <item.icon className="w-4 h-4" />
                {item.label}
              </Link>
            );
          })}
        </div>
      </aside>
      <main className="lg:col-span-4">
        <Outlet />
      </main>
    </div>
  );
}
