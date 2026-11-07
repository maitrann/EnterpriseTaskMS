# P2-01 Comments/Mention/Visibility Evidence 20261107-175924

- BaseUrl: `https://localhost:7154/api`
- PowerShell: 5.1.19041.6456
- Task QA: 822ffb8b-2d23-48b8-9eae-30f3d8c3cfc8
- Ket qua: PASS 15 / FAIL 0 (tong 15)

| ID | Mo ta | Ket qua | Chi tiet |
| --- | --- | :-: | --- |
| CMT-01 | Admin tao public + internal comment -> 201/201 | PASS | pub=201 int=201 |
| CMT-02 | Primary assignee (empIt): thay ca 2, canWriteInternal=true | PASS | status=200 total=2 cwi=True |
| CMT-03 | Watcher: chi thay public (total=1), khong thay internal, canWriteInternal=false | PASS | status=200 total=1 cwi=False |
| CMT-04 | Manager IT (in-scope): thay ca 2 | PASS | status=200 total=2 |
| CMT-05 | Manager HR (out-of-scope): 404 | PASS | status=404 |
| CMT-06 | Employee HR (unrelated): 404 | PASS | status=404 |
| CMT-07 | Watcher POST internal -> 403 | PASS | status=403 |
| CMT-08 | Employee HR POST comment (khong co quyen task) -> 404 | PASS | status=404 |
| CMT-09 | Mention user khong co quyen (empHr) -> 409 | PASS | status=409 |
| CMT-10 | Sau mention, empHr van 404 (mention KHONG cap quyen) | PASS | status=404 |
| CMT-11 | Mention user co quyen (empIt) -> 201 | PASS | status=201 |
| CMT-12 | Reply sai visibility (public reply len internal) -> 409 | PASS | status=409 |
| CMT-13 | Mention picker: internal LOAI watcher, public CO watcher | PASS | int=200 pub=200 wInInt=False wInPub=True |
| CMT-14 | Scope-before-paging: watcher total chi dem public, khong lo internal | PASS | total=4 pubItems=4 |
| CMT-15 | Boundary content rong + >10000 -> 400/400 | PASS | empty=400 big=400 |

> Task QA-P201-* se duoc don bang teardown (khop 'QA-%'). Comment la immutable (khong xoa duoc qua API).