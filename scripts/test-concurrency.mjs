/**
 * Script kiểm thử chống đặt vượt số chỗ khi nhiều người đặt cùng lúc (PI 3.4)
 * Chạy: node scripts/test-concurrency.mjs [API_BASE_URL]
 */
const BASE_URL = (process.argv[2] || 'http://localhost:5000').replace(/\/$/, '');

async function api(path, options = {}) {
  const res = await fetch(`${BASE_URL}${path}`, {
    ...options,
    headers: { 'Content-Type': 'application/json', ...(options.headers || {}) },
  });
  const text = await res.text();
  let data = null;
  try { data = JSON.parse(text); } catch { data = text; }
  return { status: res.status, data };
}

async function main() {
  console.log(`\n=== KIEM THU CHONG DAT VUOT SO CHO (CONCURRENCY TEST - PI 3.4) ===`);
  console.log(`API: ${BASE_URL}`);

  // 1. Login as Admin to create an isolated test departure with exact 5 seats
  const adminLogin = await api('/api/auth/login', {
    method: 'POST',
    body: JSON.stringify({ email: 'admin@viettravel.vn', password: 'Admin@123' }),
  });
  if (adminLogin.status !== 200) throw new Error(`Admin login failed: ${JSON.stringify(adminLogin)}`);
  const adminToken = adminLogin.data.token;

  const toursRes = await api('/api/tours');
  const tourId = toursRes.data[0].id;

  const depDate = new Date(Date.now() + 95 * 86400000).toISOString().slice(0, 10);
  const retDate = new Date(Date.now() + 97 * 86400000).toISOString().slice(0, 10);
  const createDep = await api('/api/departures', {
    method: 'POST',
    headers: { Authorization: `Bearer ${adminToken}` },
    body: JSON.stringify({ tourId, departureDate: depDate, returnDate: retDate, price: 3000000, maxSeats: 5, availableSeats: 5, status: 'OPEN' }),
  });
  if (createDep.status !== 200) throw new Error(`Create departure failed: ${JSON.stringify(createDep)}`);
  const depId = createDep.data.id;
  console.log(`Tao lich khoi hanh test #${depId} voi dung 5 cho trong.`);

  // 2. Login as 10 distinct customers (khachhang01..10)
  const customerTokens = [];
  for (let i = 1; i <= 10; i++) {
    const email = `khachhang${String(i).padStart(2, '0')}@test.vn`;
    const login = await api('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ email, password: 'Customer@123' }),
    });
    if (login.status !== 200) throw new Error(`Customer login failed for ${email}`);
    customerTokens.push({ email, token: login.data.token });
  }

  // 3. Fire 10 simultaneous booking requests, each asking for 2 seats (20 seats requested vs 5 available!)
  console.log(`Gui dong thoi 10 request dat tour (moi request 2 cho = 20 cho) vao lich chi con 5 cho...`);
  const t0 = performance.now();
  const results = await Promise.all(
    customerTokens.map((c, idx) =>
      api('/api/bookings', {
        method: 'POST',
        headers: { Authorization: `Bearer ${c.token}` },
        body: JSON.stringify({
          departureId: depId,
          numGuests: 2,
          contactName: `Khach Dong Thoi ${idx + 1}`,
          contactPhone: '0912345678',
          contactEmail: c.email,
        }),
      })
    )
  );
  const elapsedMs = Math.round(performance.now() - t0);

  const succeeded = results.filter((r) => r.status === 200);
  const conflicts = results.filter((r) => r.status === 409);
  const others = results.filter((r) => r.status !== 200 && r.status !== 409);

  // 4. Verify remaining seats on departure
  const depsRes = await api(`/api/departures?tourId=${tourId}`);
  const testDep = depsRes.data.find((d) => d.id === depId);

  console.log(`\nKet qua (thoi gian xu ly 10 request song song: ${elapsedMs}ms):`);
  console.log(`- Don dat THANH CONG (HTTP 200): ${succeeded.length} don (${succeeded.length * 2} cho)`);
  console.log(`- Don bi CHAN do het cho (HTTP 409): ${conflicts.length} don`);
  console.log(`- Loi khac: ${others.length}`);
  console.log(`- So cho con lai trong CSDL: ${testDep.availableSeats} / ${testDep.maxSeats}`);

  // Cleanup: cancel succeeded test bookings so DB stays clean
  for (const s of succeeded) {
    await api(`/api/bookings/${s.data.id}/cancel`, {
      method: 'POST',
      headers: { Authorization: `Bearer ${adminToken}` },
      body: JSON.stringify({ reason: 'Cleanup sau concurrency test' }),
    });
  }

  const passed = succeeded.length === 2 && conflicts.length === 8 && others.length === 0 && testDep.availableSeats === 1;
  console.log(`\n==> KET LUAN: ${passed ? 'PASS (KHONG BI OVERBOOKING!)' : 'FAIL'}`);
  if (!passed) process.exit(1);
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
