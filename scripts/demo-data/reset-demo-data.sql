-- ============================================================================
-- ETMS - reset the business data of a DEMO database to a small, realistic data set.
--
-- !! DESTRUCTIVE !! Deletes every task, project, inter-department request, comment,
-- notification, activity and audit row, and every department outside the six below.
-- Never run it on a database that holds real work. Back up first.
--
-- Kept as is: Auth users, profiles, roles, permissions, department scopes, sessions,
-- lookup tables and applied migrations. No password is read or changed.
--
-- Needs the seven demo profiles listed in "people" (create the Auth users first).
-- All dates are relative to the day of the run, so running it again refreshes the demo.
-- The normal triggers write the audit log, timeline and notifications; the script only
-- moves their timestamps back. All names and figures are fictional.
--
-- To run (role postgres): change 'no' to 'yes' on the SET LOCAL line, run the whole file.
-- It is one transaction: any error leaves the database unchanged.
-- ============================================================================
BEGIN;
SET LOCAL etms.confirm_demo_reset = 'no';
SET LOCAL timezone = 'Asia/Ho_Chi_Minh';

CREATE TEMP TABLE people(k text PRIMARY KEY, email text, code text, title text, dept text, id uuid) ON COMMIT DROP;
INSERT INTO people(k, email, code, title, dept) VALUES
  ('tran', 'admin.truong.tran@etms.local', 'NV001', 'Trưởng phòng CNTT',          'IT'),
  ('ha',   'thu.ha@etms.local',            'NV002', 'Giám đốc vận hành',          'HR'),
  ('linh', 'gia.linh@etms.local',          'NV003', 'Kế toán trưởng',             'ACC'),
  ('quan', 'minh.quan@etms.local',         'NV004', 'Trưởng phòng Marketing',     'MKT'),
  ('mai',  'hoang.mai@etms.local',         'NV005', 'Chuyên viên hệ thống',       'IT'),
  ('anh',  'ngoc.anh@etms.local',          'NV006', 'Chuyên viên sự kiện',        'EV'),
  ('nam',  'bao.nam@etms.local',           'NV007', 'Chuyên viên tuyển dụng',     'REC');
UPDATE people SET id = p.id FROM public.profiles p WHERE lower(p.email) = people.email;

DO $$
BEGIN
  IF current_setting('etms.confirm_demo_reset', true) IS DISTINCT FROM 'yes' THEN
    RAISE EXCEPTION 'Demo reset not confirmed: read the header of this file first. Nothing was changed.';
  END IF;
  IF EXISTS (SELECT 1 FROM people WHERE id IS NULL) THEN
    RAISE EXCEPTION 'Missing demo profiles: %', (SELECT string_agg(email, ', ') FROM people WHERE id IS NULL);
  END IF;
END $$;

-- ---------- 1. Clear ----------
ALTER TABLE public.audit_logs DISABLE TRIGGER trg_audit_logs_append_only;
SET LOCAL session_replication_role = replica;  -- no audit/notification noise while deleting
DELETE FROM public.ai_task_insights;      DELETE FROM public.ai_request_logs;
DELETE FROM public.embedding_index;       DELETE FROM public.notifications;
DELETE FROM public.task_activities;       DELETE FROM public.task_comment_mentions;
DELETE FROM public.task_comments;         DELETE FROM public.task_extension_requests;
DELETE FROM public.attachments;           DELETE FROM public.subtasks;
DELETE FROM public.task_assignments;      DELETE FROM public.task_tags;
DELETE FROM public.task_dependencies;     DELETE FROM public.task_templates;
DELETE FROM public.tasks;                 DELETE FROM public.tags;
DELETE FROM public.project_members;       DELETE FROM public.projects;
DELETE FROM public.inter_request_messages; DELETE FROM public.inter_department_requests;
DELETE FROM public.audit_logs;
SET LOCAL session_replication_role = origin;

-- ---------- 2. Departments and people ----------
INSERT INTO public.departments(company_id, code, name)
SELECT c.id, v.code, v.code FROM (SELECT id FROM public.companies ORDER BY id LIMIT 1) c,
  (VALUES ('IT'), ('HR'), ('ACC'), ('MKT'), ('EV'), ('REC')) v(code)
WHERE NOT EXISTS (SELECT 1 FROM public.departments d WHERE d.company_id = c.id AND d.code = v.code);

UPDATE public.departments d SET name = v.name, description = v.descr, is_active = TRUE,
  manager_id = (SELECT id FROM people WHERE k = v.mgr),
  parent_department_id = (SELECT id FROM public.departments x WHERE x.code = v.parent AND x.company_id = d.company_id)
FROM (VALUES
  ('IT',  'Công nghệ thông tin', 'Hạ tầng, phần mềm nội bộ và hỗ trợ người dùng', 'tran', NULL),
  ('HR',  'Nhân sự',             'Chính sách, lương thưởng và đào tạo',           'ha',   NULL),
  ('ACC', 'Kế toán',             'Thu chi, thuế và báo cáo tài chính',            'linh', NULL),
  ('MKT', 'Marketing',           'Thương hiệu, nội dung và quảng cáo',            'quan', NULL),
  ('EV',  'Sự kiện',             'Tổ chức sự kiện, trực thuộc Marketing',         'anh',  'MKT'),
  ('REC', 'Tuyển dụng',          'Tìm kiếm ứng viên, trực thuộc Nhân sự',         'nam',  'HR')
) v(code, name, descr, mgr, parent) WHERE d.code = v.code;
DELETE FROM public.departments WHERE code IS NULL OR code NOT IN ('IT', 'HR', 'ACC', 'MKT', 'EV', 'REC');

UPDATE public.profiles p SET employee_code = people.code, job_title = people.title,
  department_id = (SELECT id FROM public.departments WHERE code = people.dept)
FROM people WHERE p.id = people.id;

-- ---------- 3. Helpers ----------
CREATE FUNCTION pg_temp.u(p text) RETURNS uuid LANGUAGE sql AS $$ SELECT id FROM people WHERE k = p $$;
CREATE FUNCTION pg_temp.dep(p text) RETURNS bigint LANGUAGE sql AS $$ SELECT id FROM public.departments WHERE code = p $$;
-- Office time "p_ago" days ago; weekends move back to Friday; never in the future.
CREATE FUNCTION pg_temp.at(p_ago numeric, p_n int) RETURNS timestamptz LANGUAGE sql AS $$
  SELECT least(d - (CASE extract(isodow FROM d) WHEN 6 THEN 1 WHEN 7 THEN 2 ELSE 0 END) * interval '1 day'
               + interval '8 hours' + ((p_n * 47) % 520) * interval '1 minute', now() - interval '10 minutes')
  FROM (SELECT (current_date - ceil(p_ago)::int)::timestamptz d) x $$;
CREATE FUNCTION pg_temp.due(p_off int) RETURNS date LANGUAGE sql AS $$
  SELECT CASE WHEN extract(isodow FROM d) < 6 THEN d WHEN p_off < 0 THEN d - (extract(isodow FROM d)::int - 5)
              ELSE d + (8 - extract(isodow FROM d)::int) END FROM (SELECT current_date + p_off d) x $$;
CREATE FUNCTION pg_temp.act(p text) RETURNS void LANGUAGE sql AS $$ SELECT set_config('request.jwt.claim.sub', coalesce(pg_temp.u(p)::text, ''), true) $$;
-- Move everything the triggers just wrote to the time of the event.
CREATE FUNCTION pg_temp.stamp(p_ts timestamptz) RETURNS void LANGUAGE plpgsql AS $$
DECLARE first_at timestamptz;
BEGIN
  SELECT min(created_at) INTO first_at FROM public.audit_logs WHERE created_at >= now();
  UPDATE public.audit_logs SET created_at = p_ts + (created_at - first_at),
    retain_until = p_ts + (created_at - first_at) + interval '365 days' WHERE created_at >= now();
  UPDATE public.task_activities SET created_at = p_ts WHERE created_at >= now();
  UPDATE public.notifications SET created_at = p_ts WHERE created_at >= now();
END $$;
CREATE TEMP TABLE times(id uuid PRIMARY KEY, updated timestamptz, completed timestamptz, closed timestamptz) ON COMMIT DROP;

-- Record the work of a task: finished checklist items halfway, the rest at p_end.
CREATE FUNCTION pg_temp.work(tid uuid, p_who text, p_sub text[], p_progress int, p_actual numeric, p_start timestamptz, p_end timestamptz) RETURNS void LANGUAGE plpgsql AS $$
DECLARE mid timestamptz := pg_temp.at(greatest(0, extract(epoch FROM now() - (p_start + (p_end - p_start) / 2)) / 86400), extract(minute FROM p_start)::int);
BEGIN
  mid := least(greatest(mid, p_start + interval '3 minutes'), p_end);
  PERFORM pg_temp.act(p_who);
  UPDATE public.subtasks st SET progress = 100, done = TRUE, completed_at = mid
    FROM unnest(p_sub) WITH ORDINALITY x(v, o) WHERE st.task_id = tid AND st.sort_order = x.o AND split_part(x.v, '|', 3) = '100';
  PERFORM pg_temp.stamp(mid);
  UPDATE public.subtasks st SET progress = split_part(x.v, '|', 3)::int
    FROM unnest(p_sub) WITH ORDINALITY x(v, o) WHERE st.task_id = tid AND st.sort_order = x.o AND split_part(x.v, '|', 3)::int BETWEEN 1 AND 99;
  UPDATE public.tasks SET actual_hours = p_actual, progress = CASE WHEN cardinality(p_sub) > 0 THEN progress ELSE p_progress END WHERE id = tid;
  PERFORM pg_temp.stamp(p_end);
END $$;

-- subtasks: 'title|person|progress'; comments: 'person|days ago|text[|mentioned person]'
CREATE FUNCTION pg_temp.task(n int, p_title text, p_descr text, p_type text, p_dept text, p_project text, p_prio int, p_sec text,
  p_creator text, p_assignee text, p_co text, p_status int, p_created numeric, p_last numeric, p_due int,
  p_est numeric, p_actual numeric, p_progress int, p_sub text[], p_com text[]) RETURNS void LANGUAGE plpgsql AS $$
DECLARE tid uuid := gen_random_uuid(); path int[]; s int; i int := 0; ts timestamptz; prev timestamptz; item text; f text[]; cid uuid;
  created timestamptz := pg_temp.at(p_created, n); done_at timestamptz; close_at timestamptz; started timestamptz; frac numeric; worked boolean := false; has_sub boolean := cardinality(p_sub) > 0;
BEGIN
  path := CASE p_status WHEN 1 THEN '{}' WHEN 2 THEN '{2}' WHEN 3 THEN '{2,3}' WHEN 4 THEN '{2,3,4}' WHEN 5 THEN '{2,3,4,5}'
                        WHEN 6 THEN '{2,3,4,5,6}' WHEN 7 THEN '{2,3,7}' WHEN 8 THEN '{2,8}' END::int[];
  PERFORM pg_temp.act(p_creator);
  INSERT INTO public.tasks(id, code, project_id, title, description, task_type, source, department_id, status_id, priority_id, urgency_level,
    security_level, is_confidential, reporter_id, created_by, start_date, due_date, progress, subtask_progress_auto_sync, estimated_hours, actual_hours, created_at)
  VALUES (tid, 'CV-' || lpad(n::text, 6, '0'), (SELECT id FROM public.projects WHERE code = p_project), p_title, p_descr, p_type,
    CASE WHEN p_project IS NULL THEN 'manual' ELSE 'project' END, pg_temp.dep(p_dept), 1, p_prio, (ARRAY['low','medium','high','critical'])[p_prio],
    p_sec, p_sec <> 'internal', pg_temp.u(p_creator), pg_temp.u(p_creator), created::date, greatest(pg_temp.due(p_due), created::date), 0, has_sub, p_est, 0, created);
  IF p_assignee IS NOT NULL THEN
    INSERT INTO public.task_assignments VALUES (tid, pg_temp.u(p_assignee), 'assignee', pg_temp.u(p_creator), created); END IF;
  IF p_co IS NOT NULL THEN
    INSERT INTO public.task_assignments VALUES (tid, pg_temp.u(p_co), 'co_assignee', pg_temp.u(p_creator), created); END IF;
  FOREACH item IN ARRAY p_sub LOOP
    i := i + 1; f := string_to_array(item, '|');
    INSERT INTO public.subtasks(task_id, title, assignee_id, sort_order, created_at) VALUES (tid, f[1], pg_temp.u(f[2]), i, created);
  END LOOP;
  PERFORM pg_temp.stamp(created);
  prev := created; i := 0;
  FOREACH s IN ARRAY path LOOP
    i := i + 1;
    -- Assigned soon after creation, started early, later steps spread up to p_last.
    frac := CASE WHEN s = 2 THEN 0.05 WHEN s = 3 THEN 0.2 WHEN i = 2 THEN 1 ELSE 0.2 + 0.8 * (i - 2) / (cardinality(path) - 2) END;
    ts := least(greatest(pg_temp.at(p_created - (p_created - p_last) * frac, n + i * 5), prev + interval '9 minutes'), now() - interval '1 minute');
    IF s = 3 THEN started := ts;
    ELSIF started IS NOT NULL AND NOT worked THEN
      PERFORM pg_temp.work(tid, p_assignee, p_sub, p_progress, p_actual, started, ts - interval '4 minutes'); worked := true;
    END IF;
    PERFORM pg_temp.act(CASE WHEN s IN (3, 4) THEN p_assignee ELSE p_creator END);
    IF s = 5 THEN done_at := ts; ELSIF s = 6 THEN close_at := ts; END IF;
    UPDATE public.tasks SET status_id = s, completed_at = done_at, closed_at = close_at WHERE id = tid;
    PERFORM pg_temp.stamp(ts); prev := ts;
  END LOOP;
  IF p_status = 3 THEN
    ts := least(greatest(pg_temp.at(p_last, n + 20), started + interval '9 minutes'), now() - interval '1 minute');
    PERFORM pg_temp.work(tid, p_assignee, p_sub, p_progress, p_actual, started, ts); prev := ts;
  END IF;
  i := 0;
  FOREACH item IN ARRAY p_com LOOP
    i := i + 1; f := string_to_array(item, '|'); ts := greatest(pg_temp.at(f[2]::numeric, n + i * 7), created + i * interval '35 minutes');
    ts := least(ts, now() - interval '1 minute');
    PERFORM pg_temp.act(f[1]);
    INSERT INTO public.task_comments(task_id, user_id, content, created_at) VALUES (tid, pg_temp.u(f[1]), f[3], ts) RETURNING id INTO cid;
    IF f[4] IS NOT NULL THEN INSERT INTO public.task_comment_mentions VALUES (cid, pg_temp.u(f[4]), ts); END IF;
    PERFORM pg_temp.stamp(ts); prev := greatest(prev, ts);
  END LOOP;
  INSERT INTO times VALUES (tid, prev, done_at, close_at);
END $$;

-- ---------- 4. Projects ----------
INSERT INTO public.projects(code, name, description, department_id, owner_id, start_date, end_date, status, created_by, created_at)
SELECT v.code, v.name, v.descr, pg_temp.dep(v.dept), pg_temp.u(v.owner), current_date - v.s, current_date + v.e, v.st::public.project_status_code, pg_temp.u(v.owner), pg_temp.at(v.s, 11)
FROM (VALUES
  ('DA-CRM',     'Triển khai CRM nội bộ',              'Thay bảng tính bằng một hệ thống quản lý khách hàng dùng chung cho Marketing và Kế toán.', 'IT',  'tran', 58, 45, 'active'),
  ('DA-MANG',    'Nâng cấp hạ tầng mạng văn phòng',    'Thay thiết bị mạng cũ, tách mạng khách và bổ sung sao lưu cấu hình.',                       'IT',  'tran', 40, 20, 'active'),
  ('DA-YEP',     'Tiệc tất niên công ty',              'Chuẩn bị chương trình, địa điểm và truyền thông cho tiệc tất niên.',                       'MKT', 'quan', 35, 24, 'active'),
  ('DA-LUONG',   'Quyết toán lương và thuế cuối năm',  'Đối chiếu dữ liệu công, thưởng và quyết toán thuế thu nhập cá nhân.',                      'ACC', 'linh', 30, 40, 'active'),
  ('DA-ONBOARD', 'Chuẩn hóa quy trình nhận việc',      'Một danh sách việc thống nhất cho nhân sự mới giữa Nhân sự, CNTT và Kế toán.',             'HR',  'ha',   75, -9, 'completed'),
  ('DA-TRANG',   'Làm mới trang tuyển dụng',           'Khảo sát nhu cầu và lên phạm vi cho trang tuyển dụng mới.',                                'IT',  'tran', 6,  90, 'planning')
) v(code, name, descr, dept, owner, s, e, st);
INSERT INTO public.project_members(project_id, user_id, member_role, joined_at)
SELECT p.id, pg_temp.u(v.k), v.r, p.created_at FROM (VALUES
  ('DA-CRM','tran','owner'), ('DA-CRM','mai','member'), ('DA-CRM','quan','member'), ('DA-MANG','tran','owner'), ('DA-MANG','mai','member'),
  ('DA-YEP','quan','owner'), ('DA-YEP','anh','member'), ('DA-LUONG','linh','owner'), ('DA-LUONG','ha','member'),
  ('DA-ONBOARD','ha','owner'), ('DA-ONBOARD','nam','member'), ('DA-ONBOARD','mai','member'), ('DA-TRANG','tran','owner'), ('DA-TRANG','nam','member')
) v(code, k, r) JOIN public.projects p ON p.code = v.code;

-- ---------- 5. Tasks ----------
-- n, title, description, type, dept, project, priority, security, creator, assignee, co-assignee, status, created/last (days ago), due (days), estimate, actual, progress, subtasks, comments
DO $$ BEGIN
-- Công nghệ thông tin
PERFORM pg_temp.task(1, 'Khảo sát nhu cầu CRM của Marketing và Kế toán', 'Phỏng vấn hai phòng, chốt danh sách trường dữ liệu và báo cáo cần có.', 'operations','IT','DA-CRM',3,'internal','tran','mai',NULL,6,56,42,-40,16,18,100,
  '{"Phỏng vấn phòng Marketing|mai|100","Phỏng vấn phòng Kế toán|mai|100","Tổng hợp yêu cầu|mai|100"}', '{"mai|45|Đã gửi biên bản hai buổi phỏng vấn, cả hai phòng đã xác nhận.","tran|43|Tốt, dùng bản này làm phạm vi giai đoạn 1."}');
PERFORM pg_temp.task(2, 'Làm sạch danh sách khách hàng trước khi nhập', 'Gộp bản ghi trùng, chuẩn hóa số điện thoại và email.', 'operations','IT','DA-CRM',2,'internal','tran','mai','quan',5,34,8,-6,24,27,100,
  '{"Gộp bản ghi trùng|mai|100","Chuẩn hóa số điện thoại|mai|100","Marketing kiểm tra mẫu 100 dòng|quan|100"}', '{"quan|10|Mẫu 100 dòng ổn, chỉ còn 2 dòng thiếu email.","mai|9|Hai dòng đó đã bổ sung xong."}');
PERFORM pg_temp.task(3, 'Cấu hình phân quyền CRM theo phòng ban', 'Marketing xem khách hàng của mình, Kế toán chỉ xem thông tin xuất hóa đơn.', 'operations','IT','DA-CRM',3,'internal','tran','mai',NULL,3,14,2,5,20,11,0,
  '{"Định nghĩa vai trò|mai|100","Cấu hình quyền xem|mai|60","Kiểm tra bằng tài khoản thử|mai|0"}', '{"tran|3|Nhớ kiểm tra cả trường hợp nhân viên chuyển phòng.|mai","mai|2|Dạ, em sẽ thêm vào danh sách kiểm tra."}');
PERFORM pg_temp.task(4, 'Đào tạo sử dụng CRM cho Marketing', 'Hai buổi, mỗi buổi 90 phút, có tài liệu và video ghi lại.', 'support','IT','DA-CRM',2,'internal','tran','mai','quan',2,9,6,16,12,0,0,
  '{"Soạn tài liệu hướng dẫn|mai|0","Đặt phòng họp|quan|0","Tổ chức hai buổi đào tạo|mai|0"}', '{}');
PERFORM pg_temp.task(5, 'Thay switch tầng 3 và tầng 4', 'Thiết bị cũ hay treo vào giờ cao điểm. Thực hiện ngoài giờ làm việc.', 'operations','IT','DA-MANG',4,'internal','tran','mai',NULL,3,18,1,-3,16,13,0,
  '{"Nhận thiết bị|mai|100","Thay switch tầng 3|mai|100","Thay switch tầng 4|mai|40"}', '{"mai|4|Tầng 3 đã chạy ổn định. Tầng 4 trễ vì thiếu dây nhảy quang.","tran|3|Đã đặt thêm dây, dự kiến có trong tuần này."}');
PERFORM pg_temp.task(6, 'Tách mạng Wi-Fi khách khỏi mạng nội bộ', 'Khách không truy cập được máy in và máy chủ nội bộ.', 'operations','IT','DA-MANG',3,'internal','tran','mai',NULL,4,20,1,2,10,9,95, '{}', '{"mai|1|Đã tách xong và kiểm tra ở tầng 1, 2. Nhờ anh xác nhận.|tran"}');
PERFORM pg_temp.task(7, 'Tự động sao lưu cấu hình thiết bị mạng', 'Sao lưu hằng đêm, giữ 30 bản gần nhất.', 'operations','IT','DA-MANG',2,'internal','tran','mai',NULL,1,4,4,18,8,0,0, '{}', '{}');
PERFORM pg_temp.task(8, 'Rà soát tài khoản đã nghỉ việc', 'Đối chiếu danh sách nghỉ việc quý này với tài khoản email, VPN và CRM.', 'reporting','IT',NULL,3,'confidential','tran','mai','nam',3,7,1,2,6,3,50, '{}', '{"nam|2|Em đã gửi danh sách 6 nhân sự nghỉ trong quý."}');
PERFORM pg_temp.task(9, 'Gia hạn chứng chỉ SSL cho cổng nội bộ', 'Chứng chỉ hiện tại hết hạn trong tháng tới.', 'operations','IT',NULL,3,'internal','tran','mai',NULL,6,22,15,-12,2,1.5,100, '{}', '{"mai|15|Đã gia hạn và kiểm tra trên cả ba tên miền phụ."}');
PERFORM pg_temp.task(10, 'Kiểm tra khôi phục dữ liệu từ bản sao lưu', 'Khôi phục thử lên máy chủ kiểm thử và ghi lại thời gian thực tế.', 'operations','IT',NULL,3,'internal','tran','tran','mai',2,5,3,9,8,0,0, '{}', '{}');
PERFORM pg_temp.task(11, 'Chuẩn bị 3 laptop cho nhân sự mới', 'Cài phần mềm chuẩn, tạo tài khoản và dán mã tài sản.', 'support','IT',NULL,2,'internal','ha','mai',NULL,3,6,1,4,6,2,0,
  '{"Cài hệ điều hành và phần mềm|mai|70","Tạo tài khoản email|mai|100","Dán mã tài sản|mai|0"}', '{}');
PERFORM pg_temp.task(12, 'Khảo sát thay thế phần mềm họp trực tuyến', 'Tạm dừng chờ chốt ngân sách năm sau.', 'reporting','IT',NULL,1,'internal','tran','mai',NULL,7,28,16,30,10,3,30, '{}', '{"tran|16|Tạm dừng, mình xem lại sau khi có ngân sách năm sau."}');
-- Nhân sự và Tuyển dụng
PERFORM pg_temp.task(13, 'Xây dựng danh sách việc cho nhân sự mới', 'Thống nhất các bước giữa Nhân sự, CNTT và Kế toán trong tuần đầu.', 'operations','HR','DA-ONBOARD',3,'internal','ha','nam','mai',6,72,38,-35,18,20,100,
  '{"Thu thập quy trình hiện tại|nam|100","Họp thống nhất ba phòng|nam|100","Ban hành danh sách|nam|100"}', '{"mai|50|Phần CNTT cần nhận thông tin trước 3 ngày làm việc.","ha|40|Đồng ý, đưa mốc 3 ngày vào quy trình."}');
PERFORM pg_temp.task(14, 'Áp dụng thử quy trình nhận việc mới', 'Chạy thử với 2 nhân sự vào làm trong tháng và ghi nhận góp ý.', 'operations','HR','DA-ONBOARD',2,'internal','ha','nam',NULL,6,36,12,-10,12,10,100, '{}', '{"nam|14|Cả hai bạn đều nhận đủ thiết bị ngay ngày đầu."}');
PERFORM pg_temp.task(15, 'Tuyển lập trình viên .NET', 'Hai vị trí, kinh nghiệm từ 2 năm, ưu tiên biết Angular.', 'operations','REC',NULL,4,'internal','ha','nam','tran',3,25,1,12,40,22,0,
  '{"Đăng tin tuyển dụng|nam|100","Lọc hồ sơ|nam|100","Phỏng vấn kỹ thuật|tran|50","Gửi thư mời nhận việc|nam|0"}', '{"nam|6|Có 14 hồ sơ, em đã chọn 5 bạn vào vòng kỹ thuật.|tran","tran|2|Đã phỏng vấn 3 bạn, có 1 bạn rất phù hợp."}');
PERFORM pg_temp.task(16, 'Tuyển chuyên viên nội dung', 'Một vị trí cho phòng Marketing, cần bài viết mẫu.', 'operations','REC',NULL,2,'internal','ha','nam','quan',2,8,5,20,24,0,0, '{}', '{}');
PERFORM pg_temp.task(17, 'Tổng hợp đánh giá nhân sự cuối năm', 'Thu phiếu tự đánh giá và nhận xét của trưởng phòng.', 'reporting','HR',NULL,3,'confidential','ha','nam',NULL,3,16,1,-1,20,14,0,
  '{"Gửi biểu mẫu|nam|100","Thu phiếu tự đánh giá|nam|80","Tổng hợp nhận xét trưởng phòng|nam|30"}', '{"nam|2|Còn thiếu nhận xét của Kế toán và Marketing, em đã nhắc."}');
PERFORM pg_temp.task(18, 'Cập nhật chính sách làm việc từ xa', 'Bổ sung quy định về giờ liên lạc và bảo mật thiết bị.', 'approval','HR',NULL,2,'internal','ha','nam','tran',4,19,2,6,8,7,90, '{}', '{"tran|4|Phần bảo mật thiết bị em đã góp ý trực tiếp vào bản nháp.","nam|2|Đã cập nhật theo góp ý, nhờ chị Hà duyệt."}');
PERFORM pg_temp.task(19, 'Lên lịch khám sức khỏe định kỳ', 'Chia theo phòng, tránh tuần chốt sổ của Kế toán.', 'operations','HR',NULL,1,'internal','ha','nam',NULL,1,3,3,28,5,0,0, '{}', '{}');
PERFORM pg_temp.task(20, 'Khảo sát mức độ hài lòng của nhân viên', 'Khảo sát ẩn danh 12 câu, có so sánh với năm trước.', 'reporting','HR',NULL,2,'internal','ha','nam',NULL,5,30,5,-4,14,13,100, '{}', '{"nam|6|Tỷ lệ phản hồi 87%, cao hơn năm trước."}');
-- Kế toán
PERFORM pg_temp.task(21, 'Đối chiếu bảng công tháng 11', 'So khớp dữ liệu chấm công với đơn nghỉ phép.', 'operations','ACC','DA-LUONG',3,'internal','linh','linh','ha',6,29,20,-17,10,9,100, '{}', '{"linh|21|Đã khớp, có 3 trường hợp cần bổ sung đơn nghỉ phép."}');
PERFORM pg_temp.task(22, 'Tính thưởng cuối năm', 'Áp dụng quy chế thưởng đã duyệt, cần Giám đốc xác nhận trước khi chi.', 'approval','ACC','DA-LUONG',4,'restricted','linh','linh','ha',3,12,1,7,16,8,0,
  '{"Tổng hợp kết quả đánh giá|linh|50","Lập bảng tính thưởng|linh|40","Trình duyệt|linh|0"}', '{"ha|3|Dùng kết quả đánh giá chính thức, đừng dùng bản nháp nhé."}');
PERFORM pg_temp.task(23, 'Chuẩn bị quyết toán thuế thu nhập cá nhân', 'Thu ủy quyền quyết toán và kiểm tra người phụ thuộc.', 'operations','ACC','DA-LUONG',3,'internal','linh','linh',NULL,2,8,5,34,30,0,0,
  '{"Thu giấy ủy quyền|linh|0","Kiểm tra người phụ thuộc|linh|0","Lập tờ khai|linh|0"}', '{}');
PERFORM pg_temp.task(24, 'Đối chiếu công nợ nhà cung cấp', 'Gửi thư xác nhận công nợ cho 12 nhà cung cấp chính.', 'operations','ACC',NULL,3,'internal','linh','linh',NULL,3,17,2,-5,12,8,65, '{}', '{"linh|2|Đã nhận 8/12 xác nhận, đang gọi nhắc 4 đơn vị còn lại."}');
PERFORM pg_temp.task(25, 'Lập báo cáo dòng tiền tháng 11', 'Kèm dự báo ba tháng tới.', 'reporting','ACC',NULL,2,'confidential','ha','linh',NULL,6,26,14,-12,8,8,100, '{}', '{"ha|14|Báo cáo rõ ràng, phần dự báo rất hữu ích."}');
PERFORM pg_temp.task(26, 'Kiểm kê tài sản cố định cuối năm', 'Phối hợp CNTT kiểm tra thiết bị theo mã tài sản.', 'operations','ACC',NULL,2,'internal','linh','linh','mai',2,6,4,4,16,0,0,
  '{"In danh sách tài sản|linh|0","Kiểm tra tầng 1 và 2|linh|0","Kiểm tra tầng 3 và 4|mai|0"}', '{}');
PERFORM pg_temp.task(27, 'Rà soát chi phí quảng cáo quý 4', 'Đối chiếu hóa đơn với ngân sách đã duyệt.', 'reporting','ACC',NULL,2,'internal','linh','linh','quan',4,15,1,1,6,6,100, '{}', '{"quan|3|Em đã gửi đủ hóa đơn của ba chiến dịch."}');
-- Marketing và Sự kiện
PERFORM pg_temp.task(28, 'Chốt địa điểm tổ chức tất niên', 'So sánh ba địa điểm về sức chứa, chi phí và chỗ gửi xe.', 'approval','EV','DA-YEP',4,'internal','quan','anh',NULL,6,33,22,-20,10,11,100,
  '{"Khảo sát ba địa điểm|anh|100","Lập bảng so sánh|anh|100","Ký hợp đồng thuê|quan|100"}', '{"anh|24|Địa điểm số 2 phù hợp nhất, đủ 180 chỗ và có bãi xe.","quan|23|Đồng ý phương án 2."}');
PERFORM pg_temp.task(29, 'Lên kịch bản chương trình tất niên', 'Khoảng 3 giờ, gồm phần trao giải và rút thăm.', 'operations','EV','DA-YEP',3,'internal','quan','anh',NULL,3,18,1,8,14,8,0,
  '{"Khung chương trình|anh|100","Kịch bản dẫn chương trình|anh|50","Danh sách giải thưởng|anh|0"}', '{"quan|2|Phần trao giải nên gọn trong 30 phút.|anh"}');
PERFORM pg_temp.task(30, 'Thiết kế thư mời và phông nền', 'Đồng bộ màu với bộ nhận diện công ty.', 'operations','MKT','DA-YEP',2,'internal','quan','anh',NULL,4,14,1,3,12,11,95, '{}', '{"anh|1|Em gửi hai phương án màu, nhờ anh chọn.|quan"}');
PERFORM pg_temp.task(31, 'Tổng hợp danh sách tham dự', 'Bao gồm người đi cùng và yêu cầu ăn chay.', 'operations','EV','DA-YEP',2,'internal','quan','anh','nam',2,5,3,10,4,0,0, '{}', '{}');
PERFORM pg_temp.task(32, 'Kế hoạch nội dung tháng 1', 'Lịch bài viết cho trang web và mạng xã hội.', 'operations','MKT',NULL,3,'internal','quan','anh',NULL,3,10,1,2,10,7,70, '{}', '{}');
PERFORM pg_temp.task(33, 'Báo cáo hiệu quả chiến dịch cuối năm', 'Chi phí trên mỗi khách hàng mới theo từng kênh.', 'reporting','MKT',NULL,3,'internal','ha','quan',NULL,3,13,2,-2,8,5,60, '{}', '{"quan|2|Đang chờ số liệu chi phí cuối cùng từ Kế toán."}');
PERFORM pg_temp.task(34, 'Cập nhật bộ nhận diện trên tài liệu nội bộ', 'Mẫu văn bản, mẫu trình chiếu và chữ ký email.', 'operations','MKT',NULL,1,'internal','quan','anh',NULL,5,32,9,-7,10,9,100, '{}', '{}');
PERFORM pg_temp.task(35, 'Tham gia hội chợ thương mại đầu năm', 'Hủy vì trùng lịch tất niên và vượt ngân sách.', 'operations','EV',NULL,2,'internal','quan','anh',NULL,8,27,18,21,20,0,0, '{}', '{"quan|18|Hủy lần này, mình đăng ký đợt giữa năm."}');
PERFORM pg_temp.task(36, 'Chụp ảnh đội ngũ cho trang giới thiệu', 'Chụp theo phòng ban, mỗi phòng khoảng 20 phút.', 'operations','MKT',NULL,1,'internal','quan',NULL,NULL,1,2,2,24,6,0,0, '{}', '{}');
END $$;

-- Deadline extension requests: one approved, one waiting.
SELECT pg_temp.act('mai');
INSERT INTO public.task_extension_requests(id, task_id, requested_due_date, reason, requested_by_user_id, requested_at)
SELECT gen_random_uuid(), id, pg_temp.due(5), 'Dây nhảy quang về trễ, cần thêm thời gian để thay tầng 4 ngoài giờ.', pg_temp.u('mai'), pg_temp.at(2, 9) FROM public.tasks WHERE code = 'CV-000005';
SELECT pg_temp.stamp(pg_temp.at(2, 9));
SELECT pg_temp.act('anh');
INSERT INTO public.task_extension_requests(id, task_id, requested_due_date, reason, requested_by_user_id, requested_at)
SELECT gen_random_uuid(), id, due_date, 'Cần thêm hai ngày để chốt khách mời trao giải.', pg_temp.u('anh'), pg_temp.at(7, 4) FROM public.tasks WHERE code = 'CV-000029';
SELECT pg_temp.stamp(pg_temp.at(7, 4));
SELECT pg_temp.act('quan');
UPDATE public.task_extension_requests SET status = 'approved', reviewed_by_user_id = pg_temp.u('quan'), reviewed_at = pg_temp.at(6, 4), review_note = 'Đồng ý, giữ nguyên các mốc còn lại.'
WHERE requested_by_user_id = pg_temp.u('anh');
SELECT pg_temp.stamp(pg_temp.at(6, 4));

-- ---------- 5b. Labels and order of work (needs migration 0012) ----------
INSERT INTO public.tags(name) SELECT v FROM unnest(ARRAY['Khách hàng','Hạ tầng','Bảo mật','Tuyển dụng','Cuối năm','Nội dung','Chính sách']) v ON CONFLICT (name) DO NOTHING;
INSERT INTO public.task_tags(task_id, tag_id)
SELECT t.id, g.id FROM (VALUES
  ('Khách hàng', ARRAY[1,2,3,4,24]), ('Hạ tầng', ARRAY[5,6,7,9,10]), ('Bảo mật', ARRAY[3,8,9,10]), ('Tuyển dụng', ARRAY[15,16,36]),
  ('Cuối năm', ARRAY[17,20,22,23,26,28,29,30,31,33]), ('Nội dung', ARRAY[16,27,30,32,34,36]), ('Chính sách', ARRAY[13,14,18])
) v(tag, numbers) CROSS JOIN unnest(v.numbers) n JOIN public.tags g ON g.name = v.tag JOIN public.tasks t ON t.code = 'CV-' || lpad(n::text, 6, '0')
ON CONFLICT DO NOTHING;-- task | waits for | set by | days ago. CV-000017 is confidential: the accountant sees that something is open, not what.
DO $$
DECLARE r record;
BEGIN
  FOR r IN SELECT * FROM (VALUES (3, 2, 'tran', 13), (4, 3, 'tran', 8), (22, 17, 'ha', 11), (23, 22, 'linh', 6), (29, 28, 'quan', 9), (32, 33, 'quan', 5)) v(n, before, who, ago) LOOP
    PERFORM pg_temp.act(r.who);
    INSERT INTO public.task_dependencies(task_id, depends_on_id, created_by, created_at)
    SELECT a.id, b.id, pg_temp.u(r.who), pg_temp.at(r.ago, r.n) FROM public.tasks a, public.tasks b
    WHERE a.code = 'CV-' || lpad(r.n::text, 6, '0') AND b.code = 'CV-' || lpad(r.before::text, 6, '0');
    PERFORM pg_temp.stamp(pg_temp.at(r.ago, r.n));
  END LOOP;
END $$;
-- ---------- 5c. Task templates (needs migration 0014) ----------
-- One repeats on the 1st of each month, starting tomorrow at the earliest; the other is used by hand.
INSERT INTO public.task_templates(department_id, name, content, repeat_kind, repeat_day, repeat_since, saved_by)
SELECT pg_temp.dep('MKT'), v.name, v.content || jsonb_build_object('AssigneeId', pg_temp.u('anh')), v.kind, v.day, CASE WHEN v.kind IS NOT NULL THEN current_date + 1 END, pg_temp.u('quan')
FROM (VALUES
  ('Báo cáo truyền thông tháng', '{"Title":"Báo cáo hiệu quả truyền thông {tháng trước}","Description":"Tổng hợp lượt tiếp cận, chi phí và số khách hàng mới theo từng kênh.","TaskType":"reporting","PriorityId":2,"EstimatedHours":6,"DueInDays":5,"Tags":["Nội dung"]}'::jsonb, 'monthly', 1),
  ('Chuẩn bị sự kiện nội bộ', '{"Title":"Chuẩn bị sự kiện ngày {ngày}","Description":"Đặt phòng, gửi thư mời, chuẩn bị nước uống và thiết bị trình chiếu.","TaskType":"operations","PriorityId":2,"EstimatedHours":8,"DueInDays":7,"Tags":[]}'::jsonb, NULL, NULL)
) v(name, content, kind, day);

-- ---------- 6. Inter-department requests ----------
-- messages: 'person|role|text'
CREATE FUNCTION pg_temp.request(n int, p_type text, p_title text, p_descr text, p_from text, p_by text, p_to text, p_owner text, p_prio text,
  p_status text, p_created numeric, p_last numeric, p_due int, p_form jsonb, p_msg text[]) RETURNS void LANGUAGE plpgsql AS $$
DECLARE rid uuid := gen_random_uuid(); path text[]; s text; i int := 0; created timestamptz := pg_temp.at(p_created, n * 3); ts timestamptz; prev timestamptz; item text; f text[];
  due date := greatest(pg_temp.due(p_due), pg_temp.at(p_created, n * 3)::date); received timestamptz; closed timestamptz; last_msg text := p_descr;
BEGIN
  path := CASE p_status WHEN 'new' THEN '{}' WHEN 'received' THEN '{received}' WHEN 'processing' THEN '{received,processing}'
    WHEN 'waiting-requester' THEN '{received,processing,waiting-requester}' WHEN 'done' THEN '{received,processing,done}' WHEN 'closed' THEN '{received,processing,done,closed}' END::text[];
  PERFORM pg_temp.act(p_by);
  INSERT INTO public.inter_department_requests(id, code, type, title, description, requester_department_id, requester_user_id, target_department_id, priority, status,
    due_date, sla_policy_key, sla_started_at, sla_due_at, form_values, latest_message, created_at)
  VALUES (rid, 'IR-' || to_char(created, 'YYYYMMDDHH24MISS'), p_type::public.inter_request_type, p_title, p_descr, pg_temp.dep(p_from), pg_temp.u(p_by), pg_temp.dep(p_to),
    p_prio::public.request_priority_code, 'new', due, p_type::public.inter_request_type, created, (due + time '17:00')::timestamptz, p_form, p_descr, created);
  PERFORM pg_temp.stamp(created); prev := created;
  FOREACH s IN ARRAY path LOOP
    i := i + 1; ts := least(greatest(pg_temp.at(p_created - (p_created - p_last) * i / cardinality(path), n * 3 + i * 5), prev + interval '12 minutes'), now() - interval '1 minute');
    PERFORM pg_temp.act(CASE WHEN s = 'closed' THEN p_by ELSE p_owner END);
    IF s = 'received' THEN received := ts; ELSIF s = 'closed' THEN closed := ts; END IF;
    UPDATE public.inter_department_requests SET status = s::public.inter_request_status, received_at = received, closed_at = closed,
      owner_id = CASE WHEN s = 'received' THEN NULL ELSE pg_temp.u(p_owner) END WHERE id = rid;
    PERFORM pg_temp.stamp(ts); prev := ts;
    IF s = 'processing' THEN
      FOREACH item IN ARRAY p_msg LOOP
        f := string_to_array(item, '|'); prev := least(prev + interval '40 minutes', now() - interval '1 minute'); PERFORM pg_temp.act(f[1]); last_msg := f[3];
        INSERT INTO public.inter_request_messages(request_id, author_user_id, author_name, author_role, author_department, body, created_at)
        SELECT rid, p.id, p.full_name, f[2]::public.request_message_role, d.name, f[3], prev FROM public.profiles p LEFT JOIN public.departments d ON d.id = p.department_id WHERE p.id = pg_temp.u(f[1]);
        PERFORM pg_temp.stamp(prev);
      END LOOP;
    END IF;
  END LOOP;
  UPDATE public.inter_department_requests SET latest_message = last_msg WHERE id = rid;
  INSERT INTO times VALUES (rid, prev, NULL, NULL);
END $$;
DO $$ BEGIN
PERFORM pg_temp.request(1,'recruitment','Tuyển 2 lập trình viên .NET','Bổ sung nhân sự cho dự án CRM nội bộ.','IT','tran','REC','nam','high','processing',26,20,14,'{"Vị trí":"Lập trình viên .NET","Số lượng":"2","Thời điểm cần":"Đầu tháng tới"}','{"nam|processor|Em đã đăng tin, dự kiến có hồ sơ đầu tiên trong tuần này.","tran|requester|Cảm ơn em, ưu tiên bạn nào đã làm Angular."}');
PERFORM pg_temp.request(2,'asset','Cấp 3 laptop cho nhân sự mới','Ba bạn vào làm đầu tháng tới, cần máy trước ngày nhận việc.','HR','ha','IT','mai','high','processing',7,5,4,'{"Loại thiết bị":"Laptop","Mục đích":"Nhân sự mới","Địa điểm giao":"Tầng 2"}','{"mai|processor|Kho còn đủ 3 máy, em đang cài đặt."}');
PERFORM pg_temp.request(3,'it-support','VPN bị ngắt khi làm việc từ xa','Cứ khoảng 20 phút lại phải đăng nhập lại.','ACC','linh','IT','mai','medium','closed',15,13,-12,'{"Hệ thống / dịch vụ":"VPN","Mức độ ảnh hưởng":"3 người dùng phòng Kế toán","Mô tả lỗi":"Mất kết nối sau khoảng 20 phút"}','{"mai|processor|Em đã tăng thời gian phiên, chị kiểm tra lại giúp em.","linh|requester|Đã ổn định cả buổi, cảm ơn em."}');
PERFORM pg_temp.request(4,'payment','Tạm ứng đặt cọc địa điểm tất niên','Đặt cọc 30% theo hợp đồng thuê địa điểm.','EV','anh','ACC','linh','high','closed',21,18,-17,'{"Số tiền đề nghị":"45.000.000 đ","Hình thức":"Tạm ứng","Mã tham chiếu":"DA-YEP"}','{"linh|processor|Chị đã chuyển khoản, em gửi lại phiếu thu nhé."}');
PERFORM pg_temp.request(5,'communication-design','Thiết kế tin tuyển dụng .NET','Hai kích thước cho trang web và mạng xã hội.','REC','nam','MKT','quan','medium','done',20,14,-13,'{"Định dạng":"Bài đăng mạng xã hội, ảnh bìa","Key message":"Cùng xây hệ thống nội bộ","Mốc phát hành":"Trong tuần"}','{"quan|processor|Đã gửi bản hoàn chỉnh, em xem lại phần mức lương."}');
PERFORM pg_temp.request(6,'procurement','Mua dây nhảy quang và tủ mạng','Vật tư còn thiếu để thay switch tầng 4.','IT','mai','ACC','linh','high','waiting-requester',5,2,3,'{"Hạng mục mua sắm":"Dây nhảy quang, tủ mạng 12U","Số lượng / ngân sách":"20 dây, 1 tủ, khoảng 9.500.000 đ","Lý do":"Thay switch tầng 4"}','{"linh|processor|Em bổ sung thêm một báo giá để đủ hai nhà cung cấp nhé."}');
PERFORM pg_temp.request(7,'legal','Rà soát hợp đồng thuê địa điểm','Kiểm tra điều khoản hủy và bồi thường.','EV','anh','HR','ha','medium','closed',27,23,-22,'{"Loại hồ sơ":"Hợp đồng thuê","Đối tác / đơn vị":"Trung tâm tiệc cưới","Mốc áp dụng":"Trước ngày đặt cọc"}','{"ha|processor|Đề nghị sửa điều khoản hủy: báo trước 15 ngày được hoàn cọc."}');
PERFORM pg_temp.request(8,'it-support','Tạo hộp thư chung cho phòng Sự kiện','Dùng để nhận xác nhận tham dự tất niên.','EV','anh','IT','mai','low','received',2,1,5,'{"Hệ thống / dịch vụ":"Email","Mức độ ảnh hưởng":"Phòng Sự kiện","Mô tả lỗi":"Yêu cầu tạo mới"}','{}');
PERFORM pg_temp.request(9,'payment','Thanh toán quảng cáo tháng 12','Ba hóa đơn đã đối chiếu với ngân sách.','MKT','quan','ACC','linh','medium','new',1,1,6,'{"Số tiền đề nghị":"28.600.000 đ","Hình thức":"Thanh toán","Mã tham chiếu":"QC-T12"}','{}');
PERFORM pg_temp.request(10,'procurement','Mua 10 ghế văn phòng cho tầng 2','Thay ghế hỏng, ưu tiên phòng Kế toán.','ACC','linh','HR','ha','low','processing',12,4,-2,'{"Hạng mục mua sắm":"Ghế văn phòng","Số lượng / ngân sách":"10 ghế, tối đa 15.000.000 đ","Lý do":"Thay ghế hỏng"}','{"ha|processor|Nhà cung cấp hẹn giao trễ vài ngày, chị sẽ cập nhật."}');
END $$;

-- ---------- 7. Finish: timestamps the "updated_at" triggers overwrote ----------
SELECT set_config('request.jwt.claim.sub', '', true);
SET LOCAL session_replication_role = replica;
UPDATE public.tasks t SET updated_at = x.updated, last_activity_at = x.updated, completed_at = x.completed, closed_at = x.closed FROM times x WHERE x.id = t.id;
UPDATE public.subtasks s SET updated_at = least(coalesce(s.completed_at, x.updated), x.updated) FROM times x WHERE x.id = s.task_id;
UPDATE public.task_comments SET updated_at = NULL;
UPDATE public.projects SET updated_at = NULL;
UPDATE public.inter_department_requests r SET updated_at = x.updated FROM times x WHERE x.id = r.id;
UPDATE public.notifications SET is_read = TRUE, read_at = created_at + interval '3 hours' WHERE created_at < now() - interval '3 days';
-- Only older databases have this counter; codes now follow the highest one in use.
SELECT setval(to_regclass('public.task_code_seq'), 36, true) WHERE to_regclass('public.task_code_seq') IS NOT NULL;
SET LOCAL session_replication_role = origin;
ALTER TABLE public.audit_logs ENABLE TRIGGER trg_audit_logs_append_only;
COMMIT;
