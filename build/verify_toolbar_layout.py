"""Structural toolbar regressions; not a substitute for rendered WinUI QA."""
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / 'src' / 'VideoPresenter.App'
source = (APP / 'MainWindow.xaml').read_text(encoding='utf-8-sig')
code = (APP / 'MainWindow.xaml.cs').read_text(encoding='utf-8-sig')
tree = ET.fromstring(source)
NS = 'http://schemas.microsoft.com/winfx/2006/xaml/presentation'
XN = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
named = {e.get(XN): e for e in tree.iter() if e.get(XN)}
parents = {child: parent for parent in tree.iter() for child in parent}

def check(condition, label):
    if not condition:
        raise AssertionError(label)
    print('PASS:', label)

bar = named['ToolBar']
check(bar.tag == f'{{{NS}}}StackPanel' and len(bar) == 3, 'three separate tool surfaces, no enclosing background')
check(all(e.tag == f'{{{NS}}}Border' and e.get('Style') == '{StaticResource CapsuleSurfaceStyle}' for e in bar), 'each group owns its material surface')
check([len(named[name]) for name in ('CaptureToolGroup', 'MarkupToolGroup', 'UtilityToolGroup')] == [3, 2, 2], 'capture / markup / utilities keep their actions')
check(not any(e.tag == f'{{{NS}}}ScrollViewer' for e in bar.iter()), 'no toolbar scroll container')
check(parents[bar] is parents[named['PreviewViewport']], 'tool capsules overlay the same viewport grid')
check(list(parents[bar]).index(bar) > list(parents[bar]).index(named['PreviewViewport']), 'preview is behind the acrylic')
check(all(bar.get(k) == named['PreviewViewport'].get(k) for k in ('Grid.Row', 'Grid.Column')), 'initial overlay placement')
check(named['ToolColLeft'].get('Width') == '0', 'no empty solid toolbar rail')
check('ToolBarScroll' not in code and 'ToolBarStack' not in code, 'docking cannot restore the legacy scrolling rail')
for direction in ('Top', 'Bottom', 'Right'):
    check(f'"{direction}"' in code[code.index('private void ApplyToolbarPosition()'):code.index('private void AnimateToolGroups()')], f'{direction} docking remains connected')
ann = named['AnnotationToolbar']
check(len(ann) == 3 and all(e.tag == f'{{{NS}}}Border' for e in ann), 'annotation actions are grouped into three capsules')
check(not any(e is ann for e in named['PreviewContainer'].iter()), 'annotation tools do not zoom or get baked into captures')
check(named['EraserButton'].get('ToolTipService.ToolTip') == '橡皮', 'eraser tooltip is only the action name')
check(all(s not in source for s in ('点中哪一笔', '橡皮擦为局部擦除', '不是整笔')), 'no eraser explanation copy')
for handler in ('UndoAnnotation_Click', 'ClearAnnotation_Click', 'ExitAnnotation_Click'):
    check(any(e.get('Click') == handler for e in ann.iter()), handler + ' is preserved')
brushes = [e for e in tree.iter() if e.tag == f'{{{NS}}}AcrylicBrush']
check(len(brushes) == 2 and all(0 < float(e.get('TintOpacity')) < 1 for e in brushes), 'light and dark translucent acrylic brushes')
check('AnimationsEnabled' in code and '_annotationToolbarAnimation?.Stop()' in code, 'animations respect system preference and interrupt safely')
print('Toolbar structural checks complete. Native rendering still requires Windows.')
