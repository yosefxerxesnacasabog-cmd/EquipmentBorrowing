"""Supervised MA6 environment. Starts local services; never automates UI input."""
import argparse
import copy
import http.client
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import queue
import shutil
import socket
import subprocess
import threading
import time
import urllib.error
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / 'docs/evidence/lab6/phase5-manual-api.json'
CONTROL = ROOT / 'TestResults/phase5-manual-control.txt'
PRIVATE = ROOT / 'TestResults/phase5-manual'
DB = 'lab6_' + uuid.uuid4().hex
D = '2026-11-10'
events = []
lock = threading.Lock()
api = None
desktop = None
server = None
target = ''
delay = 0
expected = None


def record(**event):
    with lock:
        events.append(event)
        OUTPUT.parent.mkdir(parents=True, exist_ok=True)
        OUTPUT.write_text(json.dumps({'localDate': time.strftime('%Y-%m-%d'),
            'fixedLocalDate': D, 'manualObservationStatus': 'Not inferred by harness; record actual student observations separately.',
            'events': events}, indent=2) + '\n', encoding='utf-8')


def sql(statement, database=DB):
    result = subprocess.run([args.psql, '-X', '-q', '-t', '-A', '-v', 'ON_ERROR_STOP=1',
                             '-d', database, '-c', statement], capture_output=True, text=True)
    if result.returncode:
        raise RuntimeError('PostgreSQL operation failed. Check local test-role configuration; credentials are not logged.')
    return result.stdout.strip()


def snapshot():
    return json.loads(sql('''SELECT json_build_object(
      'students',(SELECT coalesce(json_agg(t ORDER BY t."Id"),'[]') FROM "Students" t),
      'equipment',(SELECT coalesce(json_agg(t ORDER BY t."Id"),'[]') FROM "Equipment" t),
      'borrowings',(SELECT coalesce(json_agg(t ORDER BY t."Id"),'[]') FROM "Borrowings" t))::text'''))


def connection_string(broken=False):
    values = {'Host': os.environ.get('PGHOST', 'localhost'),
              'Port': '1' if broken else os.environ.get('PGPORT', '5432'),
              'Database': DB, 'Username': os.environ.get('PGUSER', ''), 'Timeout': '2'}
    if os.environ.get('PGPASSWORD'):
        values['Password'] = os.environ['PGPASSWORD']
    return ';'.join(k + '="' + v.replace('"', '""') + '"' for k, v in values.items())


def stop_api():
    global api
    if api is not None:
        pid = api.pid
        api.terminate()
        api.wait(timeout=15)
        record(kind='process', action='API stopped', pid=pid)
        api = None


def start_api(broken=False):
    global api, target
    stop_api()
    env = os.environ.copy()
    env['EQUIPMENT_BORROWING_CONNECTION'] = connection_string(broken)
    env['ASPNETCORE_ENVIRONMENT'] = env['DOTNET_ENVIRONMENT'] = 'Production'
    api_root = ROOT / 'src/EquipmentBorrowing.Api'
    api = subprocess.Popen(['dotnet', f'bin/{args.configuration}/net10.0/EquipmentBorrowing.Api.dll',
                            '--urls', 'http://127.0.0.1:0'], cwd=api_root, env=env,
                           stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                           creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
    ready = queue.Queue()
    current = api

    def drain():
        with (PRIVATE / f'api-{current.pid}.log').open('w', encoding='utf-8') as log:
            for line in current.stdout:
                log.write(line)
                if 'Now listening on: ' in line:
                    ready.put(line.split('Now listening on: ', 1)[1].strip())
    threading.Thread(target=drain, daemon=True).start()
    target = ready.get(timeout=30)
    record(kind='process', action='API started', pid=api.pid, address=target, invalidDatabaseAddress=broken)


def request(method, route, body=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(target + route, data=data, method=method,
                                 headers={'Content-Type': 'application/json'})
    try:
        response = urllib.request.urlopen(req, timeout=15)
    except urllib.error.HTTPError as error:
        response = error
    value = json.loads(response.read())
    record(kind='independent HTTP', method=method, route=route, request=body,
           status=response.code, response=value)
    return response.code, value


class Proxy(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def forward(self):
        started = time.monotonic()
        pause = delay if self.command == 'GET' else 0
        body = self.rfile.read(int(self.headers.get('Content-Length', '0')))
        if pause:
            record(kind='delay started', method=self.command, route=self.path, seconds=pause)
            time.sleep(pause)
        try:
            req = urllib.request.Request(target + self.path, data=body if body else None,
                                         method=self.command, headers={'Content-Type': 'application/json'})
            try:
                result = urllib.request.urlopen(req, timeout=5)
            except urllib.error.HTTPError as error:
                result = error
            data = result.read()
            self.send_response(result.code)
            self.send_header('Content-Type', result.headers.get('Content-Type', 'application/json'))
            self.send_header('Content-Length', str(len(data)))
            self.end_headers()
            self.wfile.write(data)
            record(kind='desktop HTTP', method=self.command, route=self.path,
                   status=result.code, response=json.loads(data),
                   elapsedSeconds=round(time.monotonic() - started, 2), configuredDelay=pause)
        except (urllib.error.URLError, TimeoutError, OSError, http.client.HTTPException):
            # Close without an HTTP response, so the UI really sees transport
            # failure instead of a proxy-generated 500 mislabeled as unreachable.
            self.close_connection = True
            try:
                self.connection.shutdown(socket.SHUT_RDWR)
            except OSError:
                pass
            record(kind='desktop HTTP', method=self.command, route=self.path,
                   status=None, outcome='No HTTP response: API unavailable',
                   elapsedSeconds=round(time.monotonic() - started, 2))

    do_GET = do_POST = do_PUT = do_PATCH = forward


def main():
    global server, desktop, delay, expected
    assert os.environ.get('PGUSER'), 'Configure PGHOST/PGPORT/PGUSER and optional PGPASSWORD locally.'
    PRIVATE.mkdir(parents=True, exist_ok=True)
    CONTROL.parent.mkdir(parents=True, exist_ok=True)
    CONTROL.unlink(missing_ok=True)
    created = False
    try:
        sql(f'CREATE DATABASE "{DB}"', os.environ.get('PGDATABASE', 'postgres'))
        created = True
        env = os.environ.copy()
        env['EQUIPMENT_BORROWING_CONNECTION'] = connection_string()
        command = [args.ef_tool] if args.ef_tool else ['dotnet', 'ef']
        command += ['database', 'update', '--project', 'src/EquipmentBorrowing.Infrastructure',
                    '--startup-project', 'src/EquipmentBorrowing.Infrastructure', '--no-build']
        with (PRIVATE / 'migration.log').open('w') as log:
            subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=log, check=True)
        fixture = (ROOT / 'tests/EquipmentBorrowing.IntegrationTests/Fixtures/reset.sql').read_text()
        sql('BEGIN;\n' + fixture.replace('@d', "DATE '" + D + "'") + '\nCOMMIT;')
        expected = snapshot()
        record(kind='initial fresh PostgreSQL', rows=expected)
        start_api()
        assert request('GET', '/api/v1/equipment')[0] == 200
        assert request('GET', '/api/v1/students')[0] == 200
        status, spec = request('GET', '/openapi/v1.json')
        assert status == 200 and spec == json.loads((ROOT / 'src/EquipmentBorrowing.Api/openapi.json').read_text())
        record(kind='API-alone verification', passed=True, desktopNotStartedYet=True)
        server = ThreadingHTTPServer(('127.0.0.1', args.proxy_port), Proxy)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        env = os.environ.copy()
        for key in list(env):
            if key.startswith('PG') or key in ['EQUIPMENT_BORROWING_CONNECTION', 'LAB6_POSTGRES_ADMIN']:
                env.pop(key)
        env['EQUIPMENT_BORROWING_API_URL'] = f'http://127.0.0.1:{args.proxy_port}/api/v1/'
        desktop = subprocess.Popen([str(ROOT / f'src/EquipmentBorrowing.Desktop/bin/{args.configuration}/net10.0/EquipmentBorrowing.Desktop.exe')], cwd=ROOT, env=env)
        record(kind='desktop launched', databaseConfigurationRemoved=True,
               apiAddress=env['EQUIPMENT_BORROWING_API_URL'], uiAutomation=False)
        print('READY: desktop open for supervised manual checks. Control file: ' + str(CONTROL), flush=True)
        print('Commands: delay, normal, stop, failure, recover, update, finish', flush=True)
        while True:
            if CONTROL.exists():
                action = CONTROL.read_text(encoding='utf-8-sig').strip()
                if not action:
                    time.sleep(.1)
                    continue
                CONTROL.unlink()
                if action == 'delay':
                    delay = 8
                elif action == 'normal':
                    delay = 0
                elif action == 'stop':
                    delay = 0
                    stop_api()
                elif action == 'failure':
                    delay = 0
                    start_api(broken=True)
                elif action == 'recover':
                    delay = 0
                    start_api()
                elif action == 'update':
                    status, items = request('GET', '/api/v1/equipment')
                    assert status == 200
                    item = next(x for x in items if x['equipmentCode'] == 'EQ-001')
                    before = snapshot()
                    assert before == expected, 'Unexpected writes before independent update'
                    status, _ = request('PUT', f'/api/v1/equipment/{item["id"]}',
                        {'equipmentCode': 'EQ-001', 'name': 'Camera - Independent HTTP',
                         'description': 'MA6-02 cross-client update'})
                    assert status == 200
                    expected = copy.deepcopy(before)
                    row = next(x for x in expected['equipment'] if x['Id'] == item['id'])
                    row.update(Name='Camera - Independent HTTP', Description='MA6-02 cross-client update')
                    assert snapshot() == expected
                    record(kind='independent update verified in fresh PostgreSQL', before=before, after=expected)
                elif action == 'finish':
                    after = snapshot()
                    assert after == expected, 'Unexpected application writes during manual checks'
                    record(kind='final fresh PostgreSQL', rows=after, noUnintendedWrites=True)
                    print('FINISHED: machine evidence saved; user observations must be recorded separately.', flush=True)
                    break
                else:
                    raise ValueError('Unknown manual test control command')
                record(kind='manual environment control', action=action)
                print('CONTROL ' + action, flush=True)
            time.sleep(.2)
    finally:
        if server is not None:
            server.shutdown()
            server.server_close()
        if desktop is not None and desktop.poll() is None:
            desktop.terminate()
            desktop.wait(timeout=15)
        stop_api()
        if created:
            assert DB.startswith('lab6_') and len(DB) == 37 and all(x in '0123456789abcdef' for x in DB[5:])
            sql(f'DROP DATABASE "{DB}" WITH (FORCE)', os.environ.get('PGDATABASE', 'postgres'))
            record(kind='cleanup', generatedDatabaseDropped=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--psql', default=os.environ.get('PSQL', shutil.which('psql')))
    parser.add_argument('--ef-tool')
    parser.add_argument('--configuration', default='Debug', choices=['Debug', 'Release'])
    parser.add_argument('--proxy-port', type=int, default=5186)
    args = parser.parse_args()
    if not args.psql:
        parser.error('Set PSQL or pass --psql with the PostgreSQL client path.')
    main()
