# ESP32 MicroPython firmware for the AS608 attendance dashboard.
# Save this file to the ESP32 as main.py.
#
# Sensor wiring for a classic ESP32 / ESP32-WROOM:
#   AS608 TX  -> ESP32 GPIO16 (UART2 RX)
#   AS608 RX  -> ESP32 GPIO17 (UART2 TX)
#   AS608 GND -> ESP32 GND
#   AS608 VCC -> External supply matching the exact sensor board specification
#
# The computer communicates with this program through the ESP32 USB serial port
# using one JSON command per line. The sensor scans continuously except while
# an enrollment command is being processed.

from machine import UART, Pin
import time
import sys
import json

try:
    import select as uselect
except ImportError:
    try:
        import uselect
    except ImportError:
        uselect = None


HOST_BAUDRATE = 115200
SENSOR_UART_ID = 2
SENSOR_TX_PIN = 17
SENSOR_RX_PIN = 16
SENSOR_TARGET_BAUDRATE = 115200

# Onboard status LED (GPIO2 on the target ESP32 DevKit variant).
# Normal/idle state is OFF.
BOARD_LED = Pin(2, Pin.OUT)
BOARD_LED.value(0)


def led_success():
    """Known fingerprint: keep the onboard LED on for one second."""
    BOARD_LED.value(1)
    time.sleep_ms(1000)
    BOARD_LED.value(0)


def led_error():
    """Unknown fingerprint: three quick flashes."""
    for _ in range(3):
        BOARD_LED.value(1)
        time.sleep_ms(150)
        BOARD_LED.value(0)
        time.sleep_ms(150)



def emit(event, **fields):
    message = {"event": event}
    message.update(fields)
    try:
        sys.stdout.write(json.dumps(message) + "\n")
        sys.stdout.flush()
    except Exception:
        pass


class AS608Error(Exception):
    ERROR_TEXT = {
        0x01: "خطا در دریافت بسته از حسگر",
        0x02: "انگشتی روی حسگر قرار نگرفته است",
        0x03: "دریافت تصویر اثر انگشت ناموفق بود",
        0x06: "تصویر اثر انگشت کیفیت کافی ندارد",
        0x07: "نقاط ویژگی کافی در اثر انگشت پیدا نشد",
        0x08: "دو تصویر اثر انگشت با هم مطابقت ندارند",
        0x09: "اثر انگشت در حافظه پیدا نشد",
        0x0A: "ساخت الگوی اثر انگشت ناموفق بود",
        0x0B: "شناسه خارج از ظرفیت حافظه حسگر است",
        0x0C: "الگوی اثر انگشت نامعتبر است",
        0x10: "حذف اثر انگشت ناموفق بود",
        0x11: "پاک‌سازی حافظه اثر انگشت ناموفق بود",
        0x18: "خطا در نوشتن حافظه حسگر",
    }

    def __init__(self, code, operation="AS608"):
        self.code = code
        self.operation = operation
        self.message = self.ERROR_TEXT.get(code, "خطای ناشناخته حسگر")
        Exception.__init__(self, operation + ": " + self.message +
                           " (0x%02X)" % code)


class AS608:
    START_CODE = b"\xEF\x01"
    DEFAULT_ADDRESS = 0xFFFFFFFF
    DEFAULT_PASSWORD = 0x00000000
    COMMON_BAUDRATES = (57600, 115200, 38400, 19200, 9600)

    def __init__(self):
        self.address = self.DEFAULT_ADDRESS
        self.capacity = 300
        self.baudrate = 57600
        self.uart = UART(
            SENSOR_UART_ID,
            baudrate=57600,
            bits=8,
            parity=None,
            stop=1,
            tx=SENSOR_TX_PIN,
            rx=SENSOR_RX_PIN,
            rxbuf=512,
            timeout=20,
        )
        time.sleep_ms(600)

    @staticmethod
    def _u16(value):
        return bytes(((value >> 8) & 255, value & 255))

    @staticmethod
    def _u32(value):
        return bytes(((value >> 24) & 255, (value >> 16) & 255,
                      (value >> 8) & 255, value & 255))

    @staticmethod
    def _read_u16(data, index=0):
        return (data[index] << 8) | data[index + 1]

    @staticmethod
    def _read_u32(data, index=0):
        return ((data[index] << 24) | (data[index + 1] << 16) |
                (data[index + 2] << 8) | data[index + 3])

    def _flush_rx(self):
        while self.uart.any():
            self.uart.read()

    def _read_exact(self, count, deadline):
        result = bytearray()
        while len(result) < count:
            if time.ticks_diff(deadline, time.ticks_ms()) <= 0:
                raise OSError("پاسخی از درگاه سریال حسگر دریافت نشد.")
            available = self.uart.any()
            if available:
                chunk = self.uart.read(count - len(result))
                if chunk:
                    result.extend(chunk)
            else:
                time.sleep_ms(1)
        return bytes(result)

    def _read_packet(self, timeout_ms=1600):
        deadline = time.ticks_add(time.ticks_ms(), timeout_ms)
        previous = -1
        while True:
            current = self._read_exact(1, deadline)[0]
            if previous == 0xEF and current == 0x01:
                break
            previous = current
        header = self._read_exact(7, deadline)
        packet_address = self._read_u32(header, 0)
        packet_id = header[4]
        packet_length = self._read_u16(header, 5)
        if packet_length < 3 or packet_length > 512:
            raise ValueError("طول بسته پاسخ حسگر نامعتبر است.")
        body = self._read_exact(packet_length, deadline)
        payload = body[:-2]
        received = self._read_u16(body, len(body) - 2)
        expected = (packet_id + header[5] + header[6] + sum(payload)) & 0xFFFF
        if received != expected:
            raise ValueError("بررسی صحت بسته پاسخ حسگر ناموفق بود.")
        if packet_id != 0x07 or packet_address != self.address or not payload:
            raise ValueError("بسته پاسخ غیرمنتظره‌ای از حسگر دریافت شد.")
        return payload

    def _command(self, command, parameters=b"", timeout_ms=1600):
        payload = bytes((command,)) + bytes(parameters)
        length = len(payload) + 2
        length_bytes = self._u16(length)
        packet_id = 0x01
        checksum = (packet_id + length_bytes[0] + length_bytes[1] +
                    sum(payload)) & 0xFFFF
        packet = (self.START_CODE + self._u32(self.address) +
                  bytes((packet_id,)) + length_bytes + payload +
                  self._u16(checksum))
        self._flush_rx()
        if self.uart.write(packet) != len(packet):
            raise OSError("ارسال اطلاعات به حسگر کامل نشد.")
        response = self._read_packet(timeout_ms)
        return response[0], response[1:]

    @staticmethod
    def _check(code, operation):
        if code != 0:
            raise AS608Error(code, operation)

    def verify_password(self):
        code, _ = self._command(0x13, self._u32(self.DEFAULT_PASSWORD))
        self._check(code, "بررسی رمز حسگر")

    def read_parameters(self):
        code, data = self._command(0x0F)
        self._check(code, "خواندن تنظیمات حسگر")
        if len(data) < 16:
            raise ValueError("اطلاعات تنظیمات حسگر ناقص است.")
        capacity = self._read_u16(data, 4)
        address = self._read_u32(data, 8)
        baud_multiplier = self._read_u16(data, 14)
        if capacity:
            self.capacity = capacity
        self.address = address
        return baud_multiplier * 9600 if baud_multiplier else None

    def set_baudrate(self, baudrate):
        if baudrate < 9600 or baudrate > 115200 or baudrate % 9600:
            raise ValueError("سرعت ارتباط سریال پشتیبانی نمی‌شود.")
        multiplier = baudrate // 9600
        code, _ = self._command(0x0E, bytes((4, multiplier)))
        self._check(code, "تنظیم سرعت ارتباط حسگر")
        time.sleep_ms(150)
        self.uart.init(baudrate=baudrate, bits=8, parity=None, stop=1)
        self.baudrate = baudrate
        time.sleep_ms(60)
        self.verify_password()

    def connect(self):
        connected = False
        for baudrate in self.COMMON_BAUDRATES:
            self.uart.init(baudrate=baudrate, bits=8, parity=None, stop=1)
            self.baudrate = baudrate
            time.sleep_ms(35)
            try:
                self.verify_password()
                connected = True
                break
            except Exception:
                self._flush_rx()
        if not connected:
            raise OSError("از AS608 پاسخی دریافت نشد. تغذیه، اتصال زمین، جابه‌جایی TX/RX و سطح ولتاژ UART را بررسی کنید.")

        try:
            current = self.read_parameters()
            if current and current != SENSOR_TARGET_BAUDRATE:
                self.set_baudrate(SENSOR_TARGET_BAUDRATE)
        except Exception:
            pass
        self.verify_password()
        return self.capacity

    def capture_image(self):
        code, _ = self._command(0x01, timeout_ms=1500)
        return code

    def image_to_character(self, buffer_id):
        code, _ = self._command(0x02, bytes((buffer_id,)))
        self._check(code, "تبدیل تصویر اثر انگشت")

    def create_model(self):
        code, _ = self._command(0x05, timeout_ms=5000)
        self._check(code, "ساخت الگوی اثر انگشت")

    def store_model(self, fingerprint_id, buffer_id=1):
        code, _ = self._command(0x06, bytes((buffer_id,)) +
                                self._u16(fingerprint_id), timeout_ms=5000)
        self._check(code, "ذخیره الگوی اثر انگشت")

    def search(self, buffer_id=1):
        parameters = (bytes((buffer_id,)) + self._u16(0) +
                      self._u16(self.capacity))
        code, data = self._command(0x04, parameters, timeout_ms=5000)
        if code == 0x09:
            return None
        self._check(code, "جست‌وجو در حافظه اثر انگشت")
        if len(data) < 4:
            raise ValueError("پاسخ جست‌وجوی اثر انگشت ناقص است.")
        return self._read_u16(data, 0), self._read_u16(data, 2)

    def delete(self, fingerprint_id):
        code, _ = self._command(0x0C, self._u16(fingerprint_id) +
                                self._u16(1), timeout_ms=4000)
        self._check(code, "حذف اثر انگشت")

    def template_count(self):
        code, data = self._command(0x1D)
        self._check(code, "خواندن تعداد الگوهای ذخیره‌شده")
        if len(data) < 2:
            raise ValueError("پاسخ تعداد الگوهای ذخیره‌شده ناقص است.")
        return self._read_u16(data, 0)

    def wait_for_finger(self, stage, timeout_ms=60000):
        emit("enroll_progress", stage=stage,
             message="انگشت خود را روی حسگر قرار دهید و ثابت نگه دارید.")
        start = time.ticks_ms()
        while time.ticks_diff(time.ticks_ms(), start) < timeout_ms:
            code = self.capture_image()
            if code == 0x00:
                return True
            if code not in (0x02, 0x03):
                raise AS608Error(code, "دریافت تصویر اثر انگشت")
            time.sleep_ms(70)
        raise OSError("زمان انتظار برای اثر انگشت به پایان رسید. دوباره تلاش کنید.")

    def wait_for_removal(self, stage, timeout_ms=30000):
        emit("enroll_progress", stage=stage,
             message="انگشت خود را به‌طور کامل از روی حسگر بردارید.")
        start = time.ticks_ms()
        no_finger = 0
        while time.ticks_diff(time.ticks_ms(), start) < timeout_ms:
            code = self.capture_image()
            if code == 0x02:
                no_finger += 1
                if no_finger >= 2:
                    return True
            elif code == 0x00:
                no_finger = 0
            elif code != 0x03:
                raise AS608Error(code, "انتظار برای برداشتن انگشت")
            time.sleep_ms(90)
        raise OSError("زمان انتظار برای برداشتن انگشت به پایان رسید.")

    def enroll(self, fingerprint_id):
        if fingerprint_id < 0 or fingerprint_id >= self.capacity:
            raise ValueError("شناسه اثر انگشت باید بین ۰ تا %d باشد." % (self.capacity - 1))
        emit("enroll_progress", stage="first_scan", message="مرحله اول: انگشت خود را روی حسگر قرار دهید.")
        self.wait_for_finger("first_scan")
        self.image_to_character(1)
        emit("enroll_progress", stage="remove", message="تصویر اول دریافت شد. انگشت خود را بردارید.")
        self.wait_for_removal("remove")
        emit("enroll_progress", stage="second_scan", message="مرحله دوم: همان انگشت را دوباره روی حسگر قرار دهید.")
        self.wait_for_finger("second_scan")
        self.image_to_character(2)
        emit("enroll_progress", stage="matching", message="در حال مقایسه دو تصویر اثر انگشت...")
        self.create_model()
        emit("enroll_progress", stage="saving", message="در حال ذخیره الگوی اثر انگشت در حافظه حسگر...")
        self.store_model(fingerprint_id, 1)
        emit("enroll_progress", stage="remove_after_enroll",
             message="ثبت انجام شد. انگشت را بردارید تا اسکن عادی از سر گرفته شود.")
        self.wait_until_finger_removed()

    def wait_until_finger_removed(self):
        no_finger = 0
        while no_finger < 2:
            try:
                code = self.capture_image()
                if code == 0x02:
                    no_finger += 1
                elif code == 0x00:
                    no_finger = 0
                elif code != 0x03:
                    time.sleep_ms(120)
            except Exception:
                time.sleep_ms(150)
            time.sleep_ms(100)


def setup_command_reader():
    if uselect is None:
        return None
    try:
        poller = uselect.poll()
        poller.register(sys.stdin, uselect.POLLIN)
        return poller
    except Exception:
        return None


COMMAND_POLLER = setup_command_reader()


def read_command():
    if COMMAND_POLLER is None:
        return None
    try:
        if not COMMAND_POLLER.poll(0):
            return None
        line = sys.stdin.readline()
        if not line:
            return None
        return json.loads(line.strip())
    except Exception:
        return None


def process_command(sensor, command):
    if not isinstance(command, dict):
        return
    action = command.get("cmd")
    try:
        if action == "enroll":
            fingerprint_id = int(command.get("id"))
            emit("enroll_started", id=fingerprint_id)
            sensor.enroll(fingerprint_id)
            emit("enroll_success", id=fingerprint_id,
                 template_count=sensor.template_count())
        elif action == "delete":
            fingerprint_id = int(command.get("id"))
            sensor.delete(fingerprint_id)
            emit("delete_success", id=fingerprint_id,
                 template_count=sensor.template_count())
        elif action == "ping":
            try:
                count = sensor.template_count()
            except Exception as count_error:
                count = None
                emit("sensor_warning", message="خواندن تعداد قالب‌ها ناموفق بود: %s" % count_error)
            emit("ready", capacity=sensor.capacity, baudrate=sensor.baudrate,
                 template_count=count, command_reader=(COMMAND_POLLER is not None))
        else:
            emit("command_error", message="فرمان پشتیبانی‌نشده: %s" % action)
    except Exception as error:
        if action == "enroll":
            emit("enroll_error", id=command.get("id", -1), message=str(error))
        elif action == "delete":
            emit("delete_error", id=command.get("id", -1), message=str(error))
        else:
            emit("command_error", message=str(error))


def run():
    emit("boot", message="برنامه حضور و غیاب AS608 در حال راه‌اندازی است.")
    sensor = AS608()
    while True:
        try:
            capacity = sensor.connect()
            try:
                count = sensor.template_count()
            except Exception as count_error:
                count = None
                emit("sensor_warning", message="خواندن تعداد قالب‌ها ناموفق بود: %s" % count_error)
            emit("ready", capacity=capacity, baudrate=sensor.baudrate,
                 template_count=count, command_reader=(COMMAND_POLLER is not None))
            if COMMAND_POLLER is None:
                emit("sensor_warning", message="کانال دریافت فرمان سریال از رایانه فعال نشده است؛ نسخه MicroPython و اجرای main.py را بررسی کنید.")
            break
        except Exception as error:
            emit("sensor_error", message=str(error))
            time.sleep_ms(2500)

    while True:
        command = read_command()
        if command is not None:
            process_command(sensor, command)
            continue

        try:
            code = sensor.capture_image()
            if code == 0x00:
                sensor.image_to_character(1)
                result = sensor.search(1)
                if result is None:
                    emit("unknown_fingerprint")
                    led_error()
                else:
                    fingerprint_id, confidence = result
                    emit("fingerprint", id=fingerprint_id,
                         confidence=confidence)
                    led_success()
                # Do not trigger a second attendance event while the same finger
                # remains on the reader. Resume scanning only after removal.
                sensor.wait_until_finger_removed()
            elif code in (0x02, 0x03):
                time.sleep_ms(55)
            else:
                emit("sensor_warning", message="کد خطا در دریافت تصویر: 0x%02X" % code)
                time.sleep_ms(250)
        except Exception as error:
            emit("sensor_warning", message=str(error))
            time.sleep_ms(350)


run()
