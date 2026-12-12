import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Calendar, CreditCard, FileDown, XCircle } from 'lucide-react';
import { api, formatDate, formatVnd, getErrorMessage, resolveAssetUrl } from '../../api/client';
import type { Booking } from '../../types';

const STATUS_BADGE: Record<string, string> = {
  PENDING: 'bg-amber-100 text-amber-800',
  CONFIRMED: 'bg-emerald-100 text-emerald-800',
  CANCELLED: 'bg-rose-100 text-rose-800',
  COMPLETED: 'bg-sky-100 text-sky-800',
};

const STATUS_LABEL: Record<string, string> = {
  PENDING: 'Chờ thanh toán',
  CONFIRMED: 'Đã xác nhận',
  CANCELLED: 'Đã hủy',
  COMPLETED: 'Hoàn thành',
};

const REFUND_LABEL: Record<string, string> = {
  NONE: '',
  PENDING_REFUND: 'Chờ hoàn tiền',
  REFUNDED: 'Đã hoàn tiền',
};

export function MyBookingsPage() {
  const [bookings, setBookings] = useState<Booking[]>([]);
  const [loading, setLoading] = useState(true);
  const [message, setMessage] = useState('');

  const loadBookings = async () => {
    setLoading(true);
    try {
      const res = await api.get<Booking[]>('/bookings/my');
      setBookings(res.data);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadBookings();
  }, []);

  const handlePayNow = async (bookingId: number) => {
    try {
      const res = await api.post<{ paymentUrl: string }>(`/payments/vnpay/create/${bookingId}`, null, {
        params: { frontendBaseUrl: window.location.origin },
      });
      window.location.href = res.data.paymentUrl;
    } catch (err) {
      setMessage(getErrorMessage(err));
    }
  };

  const handleCancel = async (bookingId: number) => {
    const reason = window.prompt('Nhập lý do hủy đơn đặt tour:');
    if (reason === null) return;
    try {
      await api.post(`/bookings/${bookingId}/cancel`, { reason });
      setMessage('Đã hủy đơn đặt tour và giải phóng số chỗ thành công.');
      loadBookings();
    } catch (err) {
      setMessage(getErrorMessage(err));
    }
  };

  return (
    <div className="max-w-5xl mx-auto px-4 sm:px-6 py-8">
      <h1 className="text-2xl font-extrabold text-slate-900 mb-2">Lịch sử đặt tour của tôi</h1>
      <p className="text-sm text-slate-500 mb-6">Theo dõi trạng thái đơn, thanh toán VNPay, tải lịch trình PDF và yêu cầu hủy tour.</p>

      {message && (
        <div className="mb-5 p-3.5 rounded-xl bg-sky-50 border border-sky-200 text-sky-800 text-sm font-medium">
          {message}
        </div>
      )}

      {loading ? (
        <div className="text-center py-12 text-slate-500">Đang tải danh sách đơn đặt tour...</div>
      ) : bookings.length === 0 ? (
        <div className="bg-white rounded-2xl border border-slate-200 p-12 text-center">
          <p className="text-slate-600 mb-4">Bạn chưa có đơn đặt tour nào.</p>
          <Link to="/tours" className="px-5 py-2.5 rounded-xl bg-sky-600 text-white text-sm font-semibold">
            Khám phá tour ngay
          </Link>
        </div>
      ) : (
        <div className="space-y-4">
          {bookings.map((b) => (
            <div key={b.id} className="bg-white rounded-2xl border border-slate-200 p-5 flex flex-col md:flex-row gap-4 justify-between">
              <div className="flex gap-4">
                {b.tourImageUrl && (
                  <img src={resolveAssetUrl(b.tourImageUrl)} alt={b.tourTitle} className="w-28 h-24 rounded-xl object-cover shrink-0 hidden sm:block" />
                )}
                <div className="space-y-1.5">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="font-mono text-xs font-bold text-slate-500">{b.bookingCode}</span>
                    <span className={`px-2.5 py-0.5 rounded-full text-xs font-semibold ${STATUS_BADGE[b.bookingStatus] || 'bg-slate-100'}`}>
                      {STATUS_LABEL[b.bookingStatus] || b.bookingStatus}
                    </span>
                    {b.refundStatus !== 'NONE' && (
                      <span className={`px-2.5 py-0.5 rounded-full text-xs font-semibold ${
                        b.refundStatus === 'REFUNDED' ? 'bg-teal-100 text-teal-800' : 'bg-orange-100 text-orange-800'
                      }`}>
                        {REFUND_LABEL[b.refundStatus]}
                      </span>
                    )}
                  </div>
                  <Link to={`/tours/${b.tourSlug}`} className="font-bold text-slate-900 hover:text-sky-700 block">
                    {b.tourTitle}
                  </Link>
                  <div className="text-xs text-slate-500 flex flex-wrap gap-x-4 gap-y-1">
                    <span className="inline-flex items-center gap-1"><Calendar className="w-3.5 h-3.5 text-sky-600" /> {formatDate(b.departureDate)} → {formatDate(b.returnDate)}</span>
                    <span>Số khách: <strong>{b.numGuests}</strong></span>
                    <span>Thanh toán: <strong>{b.latestPayment?.paymentStatus === 'PAID' ? 'Đã thanh toán' : 'Chưa thanh toán'}</strong></span>
                  </div>
                  {b.cancelReason && (
                    <div className="text-xs text-rose-600">Lý do hủy: {b.cancelReason}</div>
                  )}
                </div>
              </div>

              <div className="flex flex-col items-start md:items-end justify-between gap-3 shrink-0">
                <div className="text-left md:text-right">
                  <div className="text-xs text-slate-400">Tổng thanh toán</div>
                  <div className="text-lg font-extrabold text-sky-700">{formatVnd(b.finalAmount)}</div>
                </div>
                <div className="flex flex-wrap gap-2">
                  {b.itineraryPdfUrl && (
                    <a
                      href={resolveAssetUrl(b.itineraryPdfUrl)}
                      target="_blank"
                      rel="noreferrer"
                      className="px-3 py-1.5 rounded-lg bg-slate-100 hover:bg-slate-200 text-slate-700 text-xs font-semibold inline-flex items-center gap-1"
                    >
                      <FileDown className="w-3.5 h-3.5" /> Lịch trình PDF
                    </a>
                  )}
                  {b.bookingStatus === 'PENDING' && (
                    <button
                      onClick={() => handlePayNow(b.id)}
                      className="px-3 py-1.5 rounded-lg bg-sky-600 hover:bg-sky-700 text-white text-xs font-semibold inline-flex items-center gap-1"
                    >
                      <CreditCard className="w-3.5 h-3.5" /> Thanh toán VNPay
                    </button>
                  )}
                  {(b.bookingStatus === 'PENDING' || b.bookingStatus === 'CONFIRMED') && (
                    <button
                      onClick={() => handleCancel(b.id)}
                      className="px-3 py-1.5 rounded-lg bg-rose-50 hover:bg-rose-100 text-rose-700 border border-rose-200 text-xs font-semibold inline-flex items-center gap-1"
                    >
                      <XCircle className="w-3.5 h-3.5" /> Hủy đơn
                    </button>
                  )}
                </div>
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
