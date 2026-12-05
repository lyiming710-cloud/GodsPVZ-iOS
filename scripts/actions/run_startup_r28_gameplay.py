"""Drive a visible licensed Unity Editor via real X11/XTest mouse input.

The Editor helper requests points derived from the actual GameView and records
Input.mousePosition/GetMouseButton observations. This host never edits a game
save, unit, map, sun balance or assembly. Run inside xvfb-run, without -batchmode.
"""
from pathlib import Path
import argparse, hashlib, json, os, subprocess, time


def atomic_json(path, value):
    temp = path.with_suffix('.tmp')
    temp.write_text(json.dumps(value, indent=2) + '\n', 'utf-8')
    temp.replace(path)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--unity', required=True)
    parser.add_argument('--project', required=True)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    output = Path(args.output).resolve()
    output.mkdir(parents=True, exist_ok=False)
    plugin = Path(args.project) / 'Assets/Plugins/GodsPVZRuntime1.dll'
    expected = os.environ.get(
        'GODSPVZ_GAMEPLAY_CANDIDATE_SHA256',
        '9081408a2226a79e23991355108540a0260a3966a500cecf4524f3cba9dfb364')
    assert hashlib.sha256(plugin.read_bytes()).hexdigest() == expected
    env = dict(os.environ, GODSPVZ_GAMEPLAY_OUTPUT=str(output))
    if env.get('GODSPVZ_RESCUE_RECORDED_PLAY') == '1' or env.get('GODSPVZ_MENU_CASES') in (
            'natural_campaign_support_5', 'natural_campaign_support_7', 'natural_campaign_support_8'):
        wall_limit = 2050
    else:
        wall_limit = 1200 if env.get('GODSPVZ_GAMEPLAY_ROUTE') in ('desktop_play', 'desktop_menu') else 500
    command = [args.unity, '-force-glcore', '-disable-assembly-updater', 'GodsPVZRuntime1.dll', '-projectPath', args.project,
               '-executeMethod', 'GodsPVZGameplayAuditR28.Begin',
               '-logFile', str(output / 'gameplay-unity.log')]
    assert '-batchmode' not in command and '-quit' not in command
    (output / 'INVOCATION.json').write_text(json.dumps(dict(
        scope='REAL_VISIBLE_EDITOR_AND_XTEST_INPUT_NOT_IOS',
        command=command, display=env.get('DISPLAY'), candidate_sha256=expected,
        secret_values_recorded=False), indent=2) + '\n', 'utf-8')
    logs = []

    def xdo(*parameters):
        before = time.monotonic()
        result = subprocess.run(['xdotool', *map(str, parameters)],
                                env=env, capture_output=True, text=True,
                                timeout=15)
        logs.append(dict(unix_seconds=time.time(), command=['xdotool', *map(str, parameters)],
                         exit_code=result.returncode, stdout=result.stdout,
                         stderr=result.stderr,
                         duration_seconds=round(time.monotonic() - before, 4)))
        if result.returncode:
            raise RuntimeError('XTest input command failed: ' + result.stderr)
        return result.stdout

    process = None
    last_sequence = 0
    timeout = False
    exception = None
    start = time.monotonic()
    last_desktop = -100.0
    manager = None
    recorder = None
    recording_clock = None
    x_button = 1
    try:
        # Provide actual desktop services for the non-batch Editor. The earlier
        # bare-Xvfb attempt never reached executeMethod and is retained as FAIL.
        manager_log = (output / 'openbox.log').open('wb')
        manager = subprocess.Popen(['openbox', '--sm-disable'], env=env,
                                   stdout=manager_log, stderr=subprocess.STDOUT)
        time.sleep(.8)
        if env.get('GODSPVZ_RECORD_SNIPER') == '1':
            # Record only the isolated runner's virtual display.
            recording_clock = dict(start_unix_seconds=time.time(), fps=15)
            with (output / 'RECORDING-ENCODER.log').open('wb') as encoder_log:
                recorder = subprocess.Popen([
                    'ffmpeg', '-hide_banner', '-loglevel', 'warning', '-nostdin',
                    '-f', 'x11grab', '-framerate', '15', '-video_size', '1600x1000',
                    '-draw_mouse', '1', '-i', env['DISPLAY'], '-an', '-c:v', 'libx264',
                    '-preset', 'ultrafast', '-threads', '2', '-crf', '24', '-pix_fmt',
                    'yuv420p', '-movflags', '+faststart', str(output / 'R1-SNIPER.mp4')
                ], env=env, stdout=encoder_log, stderr=subprocess.STDOUT)
        with (output / 'gameplay-process.stdout.log').open('wb') as stdout, \
             (output / 'gameplay-process.stderr.log').open('wb') as stderr:
            process = subprocess.Popen(command, env=env, stdout=stdout, stderr=stderr,
                                       start_new_session=True)
            while process.poll() is None:
                elapsed = time.monotonic() - start
                if elapsed - last_desktop >= 15:
                    last_desktop = elapsed
                    # Preserve a real screen even when executeMethod is blocked
                    # by an Editor dialog before any helper report is created.
                    image = output / 'screens' / f'desktop-{int(elapsed):04d}.png'
                    image.parent.mkdir(exist_ok=True)
                    shot = subprocess.run(['import', '-window', 'root', str(image)],
                                          env=env, capture_output=True, timeout=15)
                    windows = subprocess.run(['xdotool', 'search', '--onlyvisible', '--pid', str(process.pid)],
                                             env=env, capture_output=True, text=True, timeout=10)
                    titles = []
                    for window in windows.stdout.split():
                        title = subprocess.run(['xdotool', 'getwindowname', window],env=env,capture_output=True,text=True,timeout=5)
                        titles.append(dict(window=window,title=title.stdout.strip()))
                    logs.append(dict(kind='DESKTOP_OBSERVATION',elapsed_seconds=round(elapsed,3),screenshot_exit=shot.returncode,windows=titles))
                if elapsed > 90 and not (output / 'GAMEPLAY-RESULT.json').exists():
                    exception = 'EDITOR_BOOTSTRAP_DID_NOT_REACH_HELPER_WITHIN_90_SECONDS'
                    break
                if time.monotonic() - start > wall_limit:
                    timeout = True
                    break
                request_path = output / 'INPUT-REQUEST.json'
                try:
                    request = json.loads(request_path.read_bytes()) if request_path.exists() else None
                except (json.JSONDecodeError, OSError):
                    time.sleep(.1)
                    continue
                if not request or request['sequence'] <= last_sequence:
                    time.sleep(.02 if env.get('GODSPVZ_RECORD_SNIPER') == '1' else .1)
                    continue
                last_sequence = request['sequence']
                assert request['kind'] in ('move', 'click', 'move_click', 'scroll', 'type', 'skill_key')
                assert 0 <= request['x'] < 1600 and 0 <= request['y'] < 1000
                # A sniper click can use the physically aligned pointer. Sending a
                # second move would round those same coordinates through GameView again.
                if request['kind'] != 'move_click' and not request.get('keep_cursor', False):
                    xdo('mousemove', request['x'], request['y'])
                if request['kind'] in ('click', 'move_click', 'skill_key'):
                    if request['kind'] == 'skill_key':
                        down, up, control = 'keydown', 'keyup', 'f'
                    else:
                        down, up = 'mousedown', 'mouseup'
                        control = {0: 1, 1: 3}[request['mouse_button']]
                    if request['kind'] == 'move_click':
                        xdo('mousemove', request['x'], request['y'], down, control)
                    else:
                        xdo(down, control)
                    atomic_json(output / 'INPUT-ACK.json', dict(
                        sequence=last_sequence, phase='pressed', exit_code=0,
                        detail='XTest input held until actual Unity observes two frames'))
                    release = output / f'INPUT-RELEASE-{last_sequence}.txt'
                    held = time.monotonic()
                    while not release.exists() and process.poll() is None and time.monotonic() - held < 6:
                        time.sleep(.05)
                    xdo(up, control)
                    detail = 'UNITY_OBSERVED_RELEASE' if release.exists() else 'HOST_SIX_SECOND_SAFETY_RELEASE_NOT_INPUT_ACCEPTANCE'
                elif request['kind'] == 'scroll':
                    scroll = request['scroll']
                    xdo('click', '--repeat', abs(scroll), '--delay', 85, 4 if scroll > 0 else 5)
                    detail = 'XTest wheel input delivered'
                elif request['kind'] == 'type':
                    xdo('key', '--clearmodifiers', 'ctrl+a')
                    xdo('type', '--clearmodifiers', '--delay', 60, '--', request['text'])
                    detail = 'XTest keyboard input delivered'
                else:
                    time.sleep(.6)  # Give the actual Editor player loop time to observe the move.
                    detail = 'XTest move delivered; actual Unity position checked by helper'
                location = xdo('getmouselocation', '--shell')
                atomic_json(output / 'INPUT-ACK.json', dict(
                    sequence=last_sequence, phase='complete', exit_code=0,
                    detail=detail + '\n' + location))
            if timeout or exception:
                process.terminate()
            try:
                process.wait(timeout=25)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait(timeout=15)
    except Exception as error:
        exception = repr(error)
        if process is not None and process.poll() is None:
            process.terminate()
            try:
                process.wait(timeout=20)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait(timeout=15)
    finally:
        # Release even if a game error interrupts the input handshake.
        try:
            xdo('mouseup', x_button)
        except Exception as release_error:
            logs.append(dict(cleanup_error=repr(release_error)))
        if recorder is not None:
            import signal
            if recorder.poll() is None:
                recorder.send_signal(signal.SIGINT)
            try:
                recorder.wait(timeout=15)
            except subprocess.TimeoutExpired:
                recorder.kill()
                recorder.wait(timeout=5)
            video = output / 'R1-SNIPER.mp4'
            probe = subprocess.run(['ffprobe', '-v', 'error', '-select_streams', 'v:0',
                '-show_entries', 'stream=codec_name,width,height,avg_frame_rate,duration',
                '-of', 'json', str(video)], capture_output=True, text=True)
            recording_clock.update(encoder_exit=recorder.returncode,
                bytes=video.stat().st_size if video.is_file() else 0,
                media=json.loads(probe.stdout) if probe.returncode == 0 else None,
                probe_error=probe.stderr.strip())
            atomic_json(output / 'RECORDING-CLOCK.json', recording_clock)
        if manager is not None:
            manager.terminate()
            manager.wait(timeout=10)
            manager_log.close()
        (output / 'OS-INPUT-COMMANDS.json').write_text(json.dumps(logs, indent=2) + '\n', 'utf-8')
        unchanged = hashlib.sha256(plugin.read_bytes()).hexdigest() == expected
        (output / 'HOST-RESULT.json').write_text(json.dumps(dict(
            scope='HOST_COLLECTION_ONLY_NOT_GAMEPLAY_PASS',
            unity_exit=None if process is None else process.returncode,
            timeout=timeout, exception=exception, candidate_unchanged=unchanged,
            last_input_sequence=last_sequence,
            elapsed_seconds=round(time.monotonic() - start, 3)), indent=2) + '\n', 'utf-8')
    # Exit 0 means evidence exists and collection ran. It does not mean the
    # game passed. The workflow separately evaluates GAMEPLAY-RESULT.json.
    if timeout or exception or not unchanged or process is None or process.returncode:
        raise SystemExit(79)


if __name__ == '__main__':
    main()
