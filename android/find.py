# Находит на снимке экрана элемент с нужным текстом и печатает его середину
import re
import sys
import xml.etree.ElementTree as T

try:
    for n in T.parse('android/out/u.xml').iter('node'):
        names = (n.get('text', '').strip(), n.get('content-desc', '').strip())
        if sys.argv[1] in names or sys.argv[1][0] == '~' and any(sys.argv[1][1:] in x for x in names):
            a = list(map(int, re.findall(r'\d+', n.get('bounds'))))
            print((a[0] + a[2]) // 2, (a[1] + a[3]) // 2)
            break
except Exception:
    pass
