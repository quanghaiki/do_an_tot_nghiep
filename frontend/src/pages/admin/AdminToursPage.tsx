import { useEffect, useState } from 'react';
import { Calendar, FileText, Image as ImageIcon, Plus, Trash2 } from 'lucide-react';
import { api, formatDate, formatVnd, getErrorMessage, resolveAssetUrl } from '../../api/client';
import type { Departure, Destination, TourListItem } from '../../types';

export function AdminToursPage() {
  const [tours, setTours] = useState<TourListItem[]>([]);
  const [destinations, setDestinations] = useState<Destination[]>([]);
  const [selectedTourId, setSelectedTourId] = useState<number | null>(null);
  const [departures, setDepartures] = useState<Departure[]>([]);
  const [notice, setNotice] = useState('');

  // Create Tour form
  const [showTourForm, setShowTourForm] = useState(false);
  const [tourForm, setTourForm] = useState({
    destinationId: 1,
    code: '',
    title: '',
    durationDays: 3,
    durationNights: 2,
    basePrice: 3500000,
    departureLocation: 'Hà Nội',
    transport: 'Máy bay + Xe du lịch',
    summary: '',
    isFeatured: false,
    status: 'ACTIVE',
  });

  // Create Departure form
  const [depForm, setDepForm] = useState({
    departureDate: new Date(Date.now() + 10 * 86400000).toISOString().slice(0, 10),
    returnDate: new Date(Date.now() + 12 * 86400000).toISOString().slice(0, 10),
    price: 3500000,
    maxSeats: 20,
  });

  const loadAll = async () => {
    const [tRes, dRes] = await Promise.all([
      api.get<TourListItem[]>('/tours', { params: { includeInactive: true } }),
      api.get<Destination[]>('/destinations', { params: { includeInactive: true } }),
    ]);
    setTours(tRes.data);
    setDestinations(dRes.data);
    if (dRes.data.length > 0) {
      setTourForm((f) => ({ ...f, destinationId: f.destinationId || dRes.data[0].id }));
    }
  };

  useEffect(() => {
    loadAll();
  }, []);

  const loadDepartures = async (tourId: number) => {
    setSelectedTourId(tourId);
    const res = await api.get<Departure[]>('/departures', { params: { tourId } });
    setDepartures(res.data);
  };

  const handleCreateTour = async (e: React.FormEvent) => {
    e.preventDefault();
    try {
      await api.post('/tours', {
        ...tourForm,
        itineraries: [
          { dayNumber: 1, title: 'Ngày 1: Khởi hành & nhận phòng', description: 'Đón khách, di chuyển, tham quan điểm đầu tiên.' },
          { dayNumber: tourForm.durationDays, title: `Ngày ${tourForm.durationDays}: Mua sắm & kết thúc tour`, description: 'Trả phòng, mua đặc sản, tiễn đoàn.' },
        ],
      });
      setShowTourForm(false);
      setTourForm({ ...tourForm, code: '', title: '', summary: '' });
      setNotice('Đã tạo tour mới thành công!');
      loadAll();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  const handleDeleteTour = async (id: number) => {
    if (!window.confirm('Xác nhận xóa / ngừng hoạt động tour này?')) return;
    try {
      await api.delete(`/tours/${id}`);
      setNotice('Đã cập nhật xóa/ẩn tour.');
      loadAll();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  const handleUploadImage = async (tourId: number, file?: File) => {
    if (!file) return;
    const fd = new FormData();
    fd.append('file', file);
    fd.append('isPrimary', 'true');
    try {
      await api.post(`/tours/${tourId}/images`, fd, { headers: { 'Content-Type': 'multipart/form-data' } });
      setNotice('Đã tải lên ảnh tour thành công!');
      loadAll();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  const handleUploadPdf = async (tourId: number, file?: File) => {
    if (!file) return;
    const fd = new FormData();
    fd.append('file', file);
    try {
      await api.post(`/tours/${tourId}/itinerary-pdf`, fd, { headers: { 'Content-Type': 'multipart/form-data' } });
      setNotice('Đã tải lên file lịch trình PDF thành công!');
      loadAll();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  const handleCreateDeparture = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedTourId) return;
    try {
      await api.post('/departures', { ...depForm, tourId: selectedTourId, status: 'OPEN' });
      setNotice('Đã thêm lịch khởi hành mới!');
      loadDepartures(selectedTourId);
      loadAll();
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  const handleDeleteDeparture = async (depId: number) => {
    if (!selectedTourId) return;
    try {
      await api.delete(`/departures/${depId}`);
      setNotice('Đã xóa lịch khởi hành.');
      loadDepartures(selectedTourId);
    } catch (err) {
      setNotice(getErrorMessage(err));
    }
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-extrabold text-slate-900">Quản lý Tour, Ảnh, File PDF &amp; Lịch khởi hành</h1>
          <p className="text-sm text-slate-500">Tổng số {tours.length} tour trong hệ thống</p>
        </div>
        <button
          onClick={() => setShowTourForm((v) => !v)}
          className="px-4 py-2.5 rounded-xl bg-sky-600 hover:bg-sky-700 text-white text-sm font-semibold inline-flex items-center gap-1.5"
        >
          <Plus className="w-4 h-4" /> Thêm tour mới
        </button>
      </div>

      {notice && <div className="p-3.5 rounded-xl bg-sky-50 border border-sky-200 text-sky-800 text-sm font-medium">{notice}</div>}

      {showTourForm && (
        <form onSubmit={handleCreateTour} className="bg-white rounded-2xl border border-slate-200 p-5 grid grid-cols-1 md:grid-cols-3 gap-4">
          <div>
            <label className="text-xs font-semibold text-slate-600 block mb-1">Mã tour *</label>
            <input required value={tourForm.code} onChange={(e) => setTourForm({ ...tourForm, code: e.target.value })} placeholder="VD: TOUR-QN01" className="w-full px-3 py-2 rounded-xl border border-slate-300 text-sm" />
          </div>
          <div className="md:col-span-2">
            <label className="text-xs font-semibold text-slate-600 block mb-1">Tên tour *</label>
            <input required value={tourForm.title} onChange={(e) => setTourForm({ ...tourForm, title: e.target.value })} placeholder="VD: Quy Nhơn - Kỳ Co - Eo Gió 3N2Đ" className="w-full px-3 py-2 rounded-xl border border-slate-300 text-sm" />
          </div>
          <div>
            <label className="text-xs font-semibold text-slate-600 block mb-1">Điểm đến</label>
            <select value={tourForm.destinationId} onChange={(e) => setTourForm({ ...tourForm, destinationId: Number(e.target.value) })} className="w-full px-3 py-2 rounded-xl border border-slate-300 text-sm">
              {destinations.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
            </select>
          </div>
          <div>
            <label className="text-xs font-semibold text-slate-600 block mb-1">Giá cơ bản (VNĐ)</label>
            <input type="number" required value={tourForm.basePrice} onChange={(e) => setTourForm({ ...tourForm, basePrice: Number(e.target.value) })} className="w-full px-3 py-2 rounded-xl border border-slate-300 text-sm" />
          </div>
          <div className="grid grid-cols-2 gap-2">
            <div>
              <label className="text-xs font-semibold text-slate-600 block mb-1">Số ngày</label>
              <input type="number" min={1} value={tourForm.durationDays} onChange={(e) => setTourForm({ ...tourForm, durationDays: Number(e.target.value) })} className="w-full px-3 py-2 rounded-xl border border-slate-300 text-sm" />
            </div>
            <div>
              <label className="text-xs font-semibold text-slate-600 block mb-1">Số đêm</label>
              <input type="number" min={0} value={tourForm.durationNights} onChange={(e) => setTourForm({ ...tourForm, durationNights: Number(e.target.value) })} className="w-full px-3 py-2 rounded-xl border border-slate-300 text-sm" />
            </div>
          </div>
          <div className="md:col-span-3">
            <label className="text-xs font-semibold text-slate-600 block mb-1">Mô tả ngắn</label>
            <textarea rows={2} value={tourForm.summary} onChange={(e) => setTourForm({ ...tourForm, summary: e.target.value })} className="w-full px-3 py-2 rounded-xl border border-slate-300 text-sm" />
          </div>
          <div className="md:col-span-3 flex justify-end gap-2">
            <button type="button" onClick={() => setShowTourForm(false)} className="px-4 py-2 rounded-xl bg-slate-100 text-sm font-medium">Hủy</button>
            <button type="submit" className="px-5 py-2 rounded-xl bg-sky-600 text-white text-sm font-semibold">Lưu tour</button>
          </div>
        </form>
      )}

      {/* Tours Table */}
      <div className="bg-white rounded-2xl border border-slate-200 overflow-x-auto">
        <table className="w-full text-sm text-left">
          <thead className="bg-slate-50 text-xs text-slate-500 uppercase">
            <tr>
              <th className="px-4 py-3">Tour</th>
              <th className="px-4 py-3">Điểm đến</th>
              <th className="px-4 py-3">Giá từ</th>
              <th className="px-4 py-3">Chỗ trống</th>
              <th className="px-4 py-3">Ảnh &amp; PDF</th>
              <th className="px-4 py-3 text-right">Thao tác</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {tours.map((t) => (
              <tr key={t.id} className={selectedTourId === t.id ? 'bg-sky-50/60' : 'hover:bg-slate-50'}>
                <td className="px-4 py-3">
                  <div className="font-bold text-slate-900">{t.title}</div>
                  <div className="text-xs text-slate-500">{t.code} • {t.durationDays}N{t.durationNights}Đ</div>
                </td>
                <td className="px-4 py-3 text-slate-600">{t.destinationName}</td>
                <td className="px-4 py-3 font-semibold text-sky-700">{formatVnd(t.basePrice)}</td>
                <td className="px-4 py-3 font-medium">{t.totalAvailableSeats} chỗ</td>
                <td className="px-4 py-3">
                  <div className="flex items-center gap-2">
                    <label className="cursor-pointer px-2.5 py-1 rounded-lg bg-slate-100 hover:bg-slate-200 text-xs font-medium inline-flex items-center gap-1">
                      <ImageIcon className="w-3.5 h-3.5 text-sky-600" /> Ảnh
                      <input type="file" accept="image/*" className="hidden" onChange={(e) => handleUploadImage(t.id, e.target.files?.[0])} />
                    </label>
                    <label className="cursor-pointer px-2.5 py-1 rounded-lg bg-emerald-50 hover:bg-emerald-100 text-emerald-700 text-xs font-medium inline-flex items-center gap-1">
                      <FileText className="w-3.5 h-3.5" /> PDF
                      <input type="file" accept=".pdf" className="hidden" onChange={(e) => handleUploadPdf(t.id, e.target.files?.[0])} />
                    </label>
                    {t.itineraryPdfUrl && (
                      <a href={resolveAssetUrl(t.itineraryPdfUrl)} target="_blank" rel="noreferrer" className="text-xs text-sky-600 underline">Xem</a>
                    )}
                  </div>
                </td>
                <td className="px-4 py-3 text-right space-x-2">
                  <button
                    onClick={() => loadDepartures(t.id)}
                    className="px-2.5 py-1 rounded-lg bg-sky-50 hover:bg-sky-100 text-sky-700 text-xs font-semibold inline-flex items-center gap-1"
                  >
                    <Calendar className="w-3.5 h-3.5" /> Lịch đi
                  </button>
                  <button onClick={() => handleDeleteTour(t.id)} className="p-1.5 rounded-lg text-rose-600 hover:bg-rose-50" title="Xóa/Ẩn">
                    <Trash2 className="w-4 h-4 inline" />
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {/* Departure Management Drawer */}
      {selectedTourId && (
        <div className="bg-white rounded-2xl border border-sky-200 p-5 space-y-4">
          <h2 className="font-bold text-slate-900">
            Lịch khởi hành của tour #{selectedTourId} ({departures.length} lịch)
          </h2>

          <form onSubmit={handleCreateDeparture} className="grid grid-cols-2 md:grid-cols-5 gap-3 items-end">
            <div>
              <label className="text-xs font-semibold text-slate-600 block mb-1">Ngày đi</label>
              <input type="date" required value={depForm.departureDate} onChange={(e) => setDepForm({ ...depForm, departureDate: e.target.value })} className="w-full px-2.5 py-2 rounded-xl border border-slate-300 text-sm" />
            </div>
            <div>
              <label className="text-xs font-semibold text-slate-600 block mb-1">Ngày về</label>
              <input type="date" required value={depForm.returnDate} onChange={(e) => setDepForm({ ...depForm, returnDate: e.target.value })} className="w-full px-2.5 py-2 rounded-xl border border-slate-300 text-sm" />
            </div>
            <div>
              <label className="text-xs font-semibold text-slate-600 block mb-1">Giá (VNĐ)</label>
              <input type="number" required value={depForm.price} onChange={(e) => setDepForm({ ...depForm, price: Number(e.target.value) })} className="w-full px-2.5 py-2 rounded-xl border border-slate-300 text-sm" />
            </div>
            <div>
              <label className="text-xs font-semibold text-slate-600 block mb-1">Số chỗ</label>
              <input type="number" min={1} required value={depForm.maxSeats} onChange={(e) => setDepForm({ ...depForm, maxSeats: Number(e.target.value) })} className="w-full px-2.5 py-2 rounded-xl border border-slate-300 text-sm" />
            </div>
            <button type="submit" className="py-2 px-4 rounded-xl bg-sky-600 hover:bg-sky-700 text-white text-sm font-semibold">
              + Thêm lịch
            </button>
          </form>

          <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
            {departures.map((d) => (
              <div key={d.id} className="p-3 rounded-xl border border-slate-200 flex items-center justify-between text-sm">
                <div>
                  <div className="font-bold">{formatDate(d.departureDate)} → {formatDate(d.returnDate)}</div>
                  <div className="text-xs text-slate-500">{formatVnd(d.price)} • Còn <strong>{d.availableSeats}/{d.maxSeats}</strong> chỗ ({d.status})</div>
                </div>
                <button onClick={() => handleDeleteDeparture(d.id)} className="text-rose-600 hover:bg-rose-50 p-1.5 rounded-lg">
                  <Trash2 className="w-4 h-4" />
                </button>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}
