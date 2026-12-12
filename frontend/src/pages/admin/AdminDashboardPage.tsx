import { useEffect, useState } from 'react';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { AlertCircle, CheckCircle2, Download, Map, Ticket, TrendingUp, Users } from 'lucide-react';
import { api, formatVnd } from '../../api/client';
import type { DashboardReport } from '../../types';

export function AdminDashboardPage() {
  const [report, setReport] = useState<DashboardReport | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    api.get<DashboardReport>('/reports/dashboard')
      .then((res) => setReport(res.data))
      .finally(() => setLoading(false));
  }, []);

  const handleExportCsv = async () => {
    const res = await api.get('/reports/export-csv', { responseType: 'blob' });
    const url = window.URL.createObjectURL(new Blob([res.data]));
    const a = document.createElement('a');
    a.href = url;
    a.download = `bao-cao-dat-tour-${new Date().toISOString().slice(0, 10)}.csv`;
    a.click();
    window.URL.revokeObjectURL(url);
  };

  if (loading || !report) {
    return <div className="p-10 text-center text-slate-500">Đang tải dữ liệu thống kê...</div>;
  }

  const kpis = [
    { label: 'Tổng doanh thu', value: formatVnd(report.totalRevenue), icon: TrendingUp, tone: 'bg-sky-50 text-sky-700' },
    { label: 'Tổng đơn đặt tour', value: String(report.totalBookings), icon: Ticket, tone: 'bg-indigo-50 text-indigo-700' },
    { label: 'Đơn đã xác nhận', value: String(report.confirmedBookings), icon: CheckCircle2, tone: 'bg-emerald-50 text-emerald-700' },
    { label: 'Đơn chờ hoàn tiền', value: String(report.pendingRefunds), icon: AlertCircle, tone: 'bg-orange-50 text-orange-700' },
    { label: 'Tài khoản khách hàng', value: String(report.totalCustomers), icon: Users, tone: 'bg-violet-50 text-violet-700' },
    { label: 'Tour đang hoạt động', value: String(report.activeTours), icon: Map, tone: 'bg-teal-50 text-teal-700' },
  ];

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900">Báo cáo Thống kê Doanh thu &amp; Lượt đặt</h1>
          <p className="text-sm text-slate-500">Tổng hợp số liệu kinh doanh thực tế từ cơ sở dữ liệu</p>
        </div>
        <button
          onClick={handleExportCsv}
          className="px-4 py-2.5 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-sm font-semibold inline-flex items-center gap-2 shadow-sm"
        >
          <Download className="w-4 h-4" /> Xuất báo cáo CSV (Excel)
        </button>
      </div>

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4">
        {kpis.map((k) => (
          <div key={k.label} className="bg-white rounded-2xl border border-slate-200 p-4 flex items-center gap-3.5">
            <div className={`w-11 h-11 rounded-xl flex items-center justify-center shrink-0 ${k.tone}`}>
              <k.icon className="w-5 h-5" />
            </div>
            <div>
              <div className="text-xs text-slate-500">{k.label}</div>
              <div className="text-xl font-extrabold text-slate-900">{k.value}</div>
            </div>
          </div>
        ))}
      </div>

      {/* Chart */}
      <div className="bg-white rounded-2xl border border-slate-200 p-6">
        <h2 className="font-bold text-slate-900 mb-4">Doanh thu theo tháng (6 tháng gần nhất)</h2>
        <div className="h-72">
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={report.monthlyStats}>
              <CartesianGrid strokeDasharray="3 3" stroke="#e2e8f0" />
              <XAxis dataKey="month" fontSize={12} />
              <YAxis fontSize={12} tickFormatter={(v) => `${Math.round(v / 1_000_000)}tr`} />
              <Tooltip formatter={(val: number) => formatVnd(val)} />
              <Bar dataKey="revenue" name="Doanh thu" fill="#0284c7" radius={[8, 8, 0, 0]} />
            </BarChart>
          </ResponsiveContainer>
        </div>
      </div>

      {/* Top Tours */}
      <div className="bg-white rounded-2xl border border-slate-200 overflow-hidden">
        <div className="p-5 border-b border-slate-200">
          <h2 className="font-bold text-slate-900">Top Tour có doanh thu cao nhất</h2>
        </div>
        <div className="overflow-x-auto">
          <table className="w-full text-sm text-left">
            <thead className="bg-slate-50 text-xs text-slate-500 uppercase">
              <tr>
                <th className="px-5 py-3">Tour du lịch</th>
                <th className="px-5 py-3">Điểm đến</th>
                <th className="px-5 py-3 text-right">Số đơn</th>
                <th className="px-5 py-3 text-right">Số khách</th>
                <th className="px-5 py-3 text-right">Doanh thu</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {report.topTours.map((t) => (
                <tr key={t.tourId} className="hover:bg-slate-50">
                  <td className="px-5 py-3 font-semibold text-slate-900">{t.tourTitle}</td>
                  <td className="px-5 py-3 text-slate-600">{t.destinationName}</td>
                  <td className="px-5 py-3 text-right font-medium">{t.bookingsCount}</td>
                  <td className="px-5 py-3 text-right font-medium">{t.totalGuests}</td>
                  <td className="px-5 py-3 text-right font-bold text-sky-700">{formatVnd(t.revenue)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
