"""Supervise the optional POSIX cold reference/clone overlap."""
from contextlib import contextmanager
import os
import subprocess
import time


class PlanTee:
    """Always keep the complete plan on disk; also feed the clone a bounded pipe.

    A consumer exiting early cannot invalidate a complete native reference.
    Its status and incomplete clone trace still fail the strict comparison.
    """

    def __init__(self, output, fd=None):
        self.output = output
        self.fd = fd
        self.pending = bytearray()

    def __enter__(self):
        return self

    def write(self, text):
        self.output.write(text)
        if self.fd is not None:
            self.pending.extend(text.encode("ascii"))
            if len(self.pending) >= 32 * 1024:
                self.flush()

    def flush(self):
        if self.fd is None:
            return
        data = bytes(self.pending)
        self.pending.clear()
        offset = 0
        try:
            while offset < len(data):
                count = os.write(self.fd, data[offset:])
                if count <= 0:
                    raise OSError("native capture plan pipe made no progress")
                offset += count
        except BrokenPipeError:
            self.close()

    def close(self):
        if self.fd is not None:
            os.close(self.fd)
            self.fd = None

    def __exit__(self, kind, value, traceback):
        try:
            if kind is None:
                self.flush()
        finally:
            self.close()


@contextmanager
def start_cold_pipeline(native_command, clone_command, env, log, timeout):
    """Start both processes and yield the clone after a successful full native capture."""
    if os.name != "posix":
        raise ValueError("cold replay pipeline requires POSIX pipes")
    read_fd, write_fd = os.pipe()
    native = clone = None
    deadline = time.monotonic() + timeout
    try:
        # The clone reads the original plan through its normal StreamReader.
        clone = subprocess.Popen(clone_command, env=env, stdin=read_fd, stdout=log, stderr=subprocess.STDOUT)
        os.close(read_fd)
        read_fd = None
        command = [*native_command, "--capture-plan-stream-fd", str(write_fd)]
        native = subprocess.Popen(command, pass_fds=(write_fd,))
        os.close(write_fd)
        write_fd = None
        result = native.wait(timeout=max(0.01, deadline - time.monotonic()))
        if result:
            raise subprocess.CalledProcessError(result, command)
        yield clone, deadline
    finally:
        for fd in (read_fd, write_fd):
            if fd is not None:
                os.close(fd)
        # Native failure or timeout never leaves a blocked reader/writer.
        for child in (native, clone):
            if child is not None:
                if child.poll() is None:
                    child.kill()
                child.wait()
