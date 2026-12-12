import { useEffect, useState } from 'react';
import { Check, RefreshCw, Search, X } from 'lucide-react';
import { api, formatDate, formatVnd, getErrorMessage } from '../../api/client';
import type { Booking } from '../../types';

export function AdminBookingsPage() {
  const [bookings, setBookings] = useState<Booking[]>([]);
  const [status, setStatus] = useState('');
  const [refundStatus, setRefundStatus] = useState('');
  const [keyword, setKeyword] = useState('');
  const [notice, setNotice] = useState('');

  const loadBookings = async () => {
    const res = await api.get<Booking[]>('/bookings', {
      params: {
        status: status || undefined,
        refundStatus: refundStatus || undefined,
        keyword: keyword || undefined,
      },
    });
    setBookings(res.data);
  };

  useEffect(() => {
    loadBookings();
  }, [status, refundStatus, keyword]);

  const confirmBooking = async (id: number) => {
    try {
      await api.post(`/bookings/${id}/confirm`);
      setNotice('Đã xác nhận đơn và gửi email cho khách hàng.');
      loadBookings();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  const cancelBooking = async (id: number) => {
    const reason = window.prompt('Lý do hủy đơn:');
    if (reason === null) return;
    try {
      await api.post(`/bookings/${id}/cancel`, { reason });
      setNotice('Đã hủy đơn, giải phóng chỗ và cập nhật trạng thái hoàn tiền (nếu đã thanh toán).');
      loadBookings();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  const markRefunded = async (id: number) => {
    try {
      await api.put(`/bookings/${id}/refund-status`, { refundStatus: 'REFUNDED' });
      setNotice('Đã cập nhật trạng thái hoàn tiền thành: Đã hoàn tiền.');
      loadBookings();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  const markPaid = async (id: number) => {
    try {
      await api.put(`/bookings/${id}/payment-status`, { paymentStatus: 'PAID' });
      setNotice('Đã cập nhật trạng thái thanh toán thành Đã thanh toán.');
      loadBookings();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  return (
    <div className="space-y-5">
      <div>
        <h1 className="text-2xl font-extrabold text-slate-900">Quản lý Đơn đặt tour &amp; Hoàn tiền</h1>
        <p className="text-sm text-slate-500">Xác nhận đơn, hủy đơn (tự động giải phóng chỗ) và cập nhật trạng thái hoàn tiền.</p>
      </div>

      <div className="bg-white rounded-2xl border border-slate-200 p-4 flex flex-wrap gap-3">
        <div className="relative flex-1 min-w-[200px]">
          <Search className="w-4 h-4 text-slate-400 absolute left-3 top-2.5" />
          <input
            value={keyword}
            onChange={(e) => setKeyword(e.target.value)}
            placeholder="Tìm mã đơn, tên khách, SĐT, tên tour..."
            className="w-full pl-9 pr-3 py-2 rounded-xl border border-slate-300 text-sm"
          />
        </div>
        <select value={status} onChange={(e) => setStatus(e.target.value)} className="px-3 py-2 rounded-xl border border-slate-300 text-sm">
          <option value="">Tất cả trạng thái đơn</option>
          <option value="PENDING">Chờ thanh toán</option>
          <option value="CONFIRMED">Đã xác nhận</option>
          <option value="CANCELLED">Đã hủy</option>
          <option value="COMPLETED">Hoàn thành</option>
        </select>
        <select value={refundStatus} onChange={(e) => setRefundStatus(e.target.value)} className="px-3 py-2 rounded-xl border border-slate-300 text-sm">
          <option value="">Tất cả hoàn tiền</option>
          <option value="PENDING_REFUND">Chờ hoàn tiền</option>
          <option value="REFUNDED">Đã hoàn tiền</option>
        </select>
      </div>

      {notice && <div className="p-3.5 rounded-xl bg-sky-50 border border-sky-200 text-sky-800 text-sm font-medium">{notice}</div>}

      <div className="bg-white rounded-2xl border border-slate-200 overflow-x-auto">
        <table className="w-full text-sm text-left">
          <thead className="bg-slate-50 text-xs text-slate-500 uppercase">
            <tr>
              <th className="px-4 py-3">Mã đơn / Khách</th>
              <th className="px-4 py-3">Tour &amp; Ngày đi</th>
              <th className="px-4 py-3">Thành tiền</th>
              <th className="px-4 py-3">Trạng thái</th>
              <th className="px-4 py-3 text-right">Xử lý</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {bookings.map((b) => (
              <tr key={b.id} className="hover:bg-slate-50">
                <td className="px-4 py-3">
                  <div className="font-mono text-xs font-bold text-slate-700">{b.bookingCode}</div>
                  <div className="font-semibold text-slate-900">{b.contactName}</div>
                  <div className="text-xs text-slate-500">{b.contactPhone}</div>
                </td>
                <td className="px-4 py-3">
                  <div className="font-medium text-slate-900 max-w-xs truncate">{b.tourTitle}</div>
                  <div className="text-xs text-slate-500">{formatDate(b.departureDate)} • {b.numGuests} khách</div>
                </td>
                <td className="px-4 py-3">
                  <div className="font-bold text-sky-700">{formatVnd(b.finalAmount)}</div>
                  <div className="text-xs text-slate-500">TT: {b.latestPayment?.paymentStatus || 'PENDING'}</div>
                </td>
                <td className="px-4 py-3 space-y-1">
                  <span className="inline-block px-2 py-0.5 rounded-full text-xs font-semibold bg-slate-100 text-slate-800">
                    {b.bookingStatus}
                  </span>
                  {b.refundStatus !== 'NONE' && (
                    <div className={`text-xs font-semibold ${b.refundStatus === 'REFUNDED' ? 'text-teal-700' : 'text-orange-600'}`}>
                      {b.refundStatus === 'REFUNDED' ? 'Đã hoàn tiền' : 'Chờ hoàn tiền'}
                    </div>
                  )}
                </td>
                <td className="px-4 py-3 text-right space-x-1.5 whitespace-nowrap">
                  {b.bookingStatus === 'PENDING' && (
                    <>
                      <button onClick={() => confirmBooking(b.id)} className="px-2.5 py-1 rounded-lg bg-emerald-600 text-white text-xs font-semibold inline-flex items-center gap-1">
                        <Check className="w-3.5 h-3.5" /> Xác nhận
                      </button>
                      <button onClick={() => markPaid(b.id)} className="px-2.5 py-1 rounded-lg bg-sky-50 text-sky-700 text-xs font-semibold">
                        Đã thu tiền
                      </button>
                    </>
                  )}
                  {(b.bookingStatus === 'PENDING' || b.bookingStatus === 'CONFIRMED') && (
                    <button onClick={() => cancelBooking(b.id)} className="px-2.5 py-1 rounded-lg bg-rose-50 text-rose-700 text-xs font-semibold inline-flex items-center gap-1">
                      <X className="w-3.5 h-3.5" /> Hủy
                    </button>
                  )}
                  {b.refundStatus === 'PENDING_REFUND' && (
                    <button onClick={() => markRefunded(b.id)} className="px-2.5 py-1 rounded-lg bg-orange-600 text-white text-xs font-semibold inline-flex items-center gap-1">
                      <RefreshCw className="w-3.5 h-3.5" /> Đã hoàn tiền
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
