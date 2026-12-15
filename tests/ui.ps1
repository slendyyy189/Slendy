# Interface regression test. Needs a Russian interface and the fixture: cargo run --example fixture
# Works on a new profile of its own and removes only that profile.
param([string]$Exe = "$PSScriptRoot/../bin/Slendy.exe", [int]$Port = 9377, [string]$Only = '*', [string]$Skip = '', [switch]$Keep)
$began = Get-Date
$ErrorActionPreference = 'Stop'
$Scale = 1
. "$PSScriptRoot/driver.ps1"
$Exe = (Resolve-Path $Exe).Path
$site = 'http://127.0.0.1:39871'
$name = 'QA' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$folder = "$env:LOCALAPPDATA\Slendy\Profiles\$name"
$script:failed = 0; $script:passed = 0
function Check([string]$what, $ok, $note = '') {
    if ($ok) { $script:passed++; "  ok    $what" } else { $script:failed++; "  FAIL  $what   $note" }
}
function Find-Question([string]$answer) {
    foreach ($x in $Uia::RootElement.FindAll($Near, (New-Rule $Uia::ProcessIdProperty $app.Id))) {
        $b = Get-Buttons $x | Where-Object { $_.Current.Name -eq $answer } | Select-Object -First 1
        if ($b) { return $b }
    }
}
# The name of a bookmark button is its title and its address.
function Find-Bar($window, [string]$title) {
    Get-Buttons $window | Where-Object { $_.Current.Name -eq $title -or $_.Current.Name -like "$title*http*" } | Select-Object -First 1
}
function Push-Question([string]$answer) {
    (Find-Question $answer).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Test-Case([string]$title, [scriptblock]$body) {
    if ($title -notlike $Only -or $title -like $Skip) { return }
    $title
    try { & $body } catch { Check $title $false "$($_.Exception.Message); address: $(try { Get-Address $w } catch { })" }
}
# Another browser and a password file, both invented. The store is filled through the library itself.
$fake = Join-Path ([IO.Path]::GetTempPath()) "SlendyFake-$name"
$opera = "$fake\Opera Software\Opera GX Stable\Default"
[void](New-Item -ItemType Directory -Force $opera, $folder)
[IO.File]::WriteAllText("$opera\Bookmarks", '{"roots":{"bookmark_bar":{"type":"folder","name":"Bar","children":[
{"type":"url","name":"Imported one","url":"http://127.0.0.1:39871/links?one"},
{"type":"folder","name":"Imported folder","children":[{"type":"url","name":"Inside","url":"http://127.0.0.1:39871/links?two"}]}]}}}')
[IO.File]::WriteAllText("$fake\passwords.csv", "name,url,username,password`nTest,$site/links,tester@example.com,`"not `"`"real`"`"`"`n")
Add-Type -Namespace SlendyTest -Name Lite -MemberDefinition '[DllImport("winsqlite3.dll", CharSet=CharSet.Unicode)] public static extern int sqlite3_open16(string f, out IntPtr d);
[DllImport("winsqlite3.dll", CharSet=CharSet.Ansi)] public static extern int sqlite3_exec(IntPtr d, string s, IntPtr a, IntPtr b, IntPtr c);
[DllImport("winsqlite3.dll")] public static extern int sqlite3_close(IntPtr d);'
$db = [IntPtr]::Zero
[void][SlendyTest.Lite]::sqlite3_open16("$opera\Web Data", [ref]$db)
[void][SlendyTest.Lite]::sqlite3_exec($db, "CREATE TABLE autofill(name,value,count);INSERT INTO autofill VALUES('email','form@example.com',3);INSERT INTO autofill VALUES('q','invented search',9)", [IntPtr]::Zero, [IntPtr]::Zero, [IntPtr]::Zero)
[void][SlendyTest.Lite]::sqlite3_close($db)
Add-Type -Namespace SlendyTest -Name Core -MemberDefinition '[DllImport("kernel32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr LoadLibrary(string path);
[DllImport("SlendyCore.dll", CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr dispatch(byte[] p, UIntPtr n, out UIntPtr size);'
[void][SlendyTest.Core]::LoadLibrary((Join-Path (Split-Path $Exe) 'SlendyCore.dll'))
$ask = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress @('vaultImport', '0', $folder, "$fake\passwords.csv")))
$size = [UIntPtr]::Zero
[void][SlendyTest.Core]::dispatch($ask, [UIntPtr]::new([uint64]$ask.Length), [ref]$size)
$roaming = $env:APPDATA
$env:APPDATA = $fake
$app = Start-Slendy $Exe $name
$env:APPDATA = $roaming
try {
    $w = Wait-For { Get-Windows $app | Select-Object -First 1 } 20
    if (!$w) { throw 'No window' }
    Hide-Window $w
    $Scale = $w.Current.BoundingRectangle.Height / 880
    if ($Scale -lt 1) { $Scale = 1 }
    Test-Case 'Links' {
        Open-Url $w "$site/links"
        Check 'the address opens in the same tab' (Wait-For { (Get-Tabs $w).title -eq 'Link test' })
        $p = Open-Page '/links'
        $p.Click('a', 'middle', 0)
        Check 'middle click: one tab in the background' (Wait-For { $t = @(Get-Tabs $w); $t.Count -eq 2 -and $t[0].selected }) (@(Get-Tabs $w).Count)
        $p.Click('a', 'left', 2)
        Check 'Ctrl+click: one tab in the background' (Wait-For { $t = @(Get-Tabs $w); $t.Count -eq 3 -and $t[0].selected }) (@(Get-Tabs $w).Count)
        Start-Sleep -Milliseconds 400
        Check 'background links wait for a visit' (@(Get-Targets).Count -eq 1) (@(Get-Targets).Count)
        $p.Click('a', 'middle', 8)
        Check 'Shift+middle click moves to the new tab' (Wait-For { $t = @(Get-Tabs $w); $t.Count -eq 4 -and !$t[0].selected })
        $t = @(Get-Tabs $w | Where-Object title -eq 'Link test')[0]
        $t.element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Milliseconds 300
        $p.Click('#blank', 'left', 0)
        Check 'target=_blank opens a tab and shows it' (Wait-For { $t = @(Get-Tabs $w); $t.Count -eq 5 -and ($t | Where-Object selected).url -like '*/3' }) ((Get-Tabs $w | Where-Object selected).url)
        $p.Dispose()
    }
    Test-Case 'Another browser' {
        Open-Url $w 'slendy://import'
        Check 'an installed browser is found' (Wait-For { Find-Button $w 'Перенести Opera GX' })
        Push-Button $w 'Перенести Opera GX'
        Check 'a bookmark stands below the address' (Wait-For { Find-Bar $w 'Imported one' })
        Check 'a folder is one button' (Wait-For { Find-Bar $w 'Imported folder' })
        Check 'a link of the folder is not on the bar' (!(Find-Bar $w 'Inside'))
        Push-Button $w 'Перенести Opera GX'
        Start-Sleep -Milliseconds 700
        Check 'a second import adds nothing' (@(Get-Buttons $w | Where-Object { $_.Current.Name -like 'Imported one*' }).Count -eq 1)
    }
    Test-Case 'Form names of another browser' {
        Open-Url $w 'slendy://import'
        Push-Button $w 'Перенести Opera GX'
        Start-Sleep 1
        Open-Url $w "$site/popup"
        $p = Open-Page '/popup'
        [void]$p.Eval("document.body.insertAdjacentHTML('beforeend','<input id=u type=email><input id=p type=password value=typed>')", $false)
        Push-Button $w 'Подставить логин и пароль'
        $b = Wait-For { foreach ($x in $Uia::RootElement.FindAll($Near, (New-Rule $Uia::ProcessIdProperty $app.Id))) { $f = Get-Buttons $x | Where-Object { $_.Current.Name -like 'form@example.com*' } | Select-Object -First 1; if ($f) { $f } } }
        $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Check 'a mail address from a form is filled in, a typed password stays' (Wait-For { $p.Eval("document.querySelector('#u').value+'|'+document.querySelector('#p').value", $false) -eq 'form@example.com|typed' })
        $p.Dispose()
        Open-Url $w 'slendy://logins'
        $text = { param($name) $w.FindFirst($Deep, (New-Rule $Uia::NameProperty $name)) }
        Check 'the address is in the list, a search is not' ((Wait-For { & $text 'form@example.com' }) -and !(& $text 'invented search'))
    }
    # A collapsed button stays in the automation tree, without a size.
    function Find-Key { $b = Find-Button $w 'Подставить логин и пароль'; if ($b -and !$b.Current.IsOffscreen -and $b.Current.BoundingRectangle.Width -gt 0) { $b } }
    Test-Case 'Saved logins' {
        Open-Url $w 'slendy://home'
        Check 'no key without a page' (Wait-For { !(Find-Key) }) (Find-Key)
        Open-Url $w "$site/links"
        $p = Open-Page '/links'
        Check 'a key appears where a login fits' (Wait-For { Find-Key })
        [void]$p.Eval("document.body.insertAdjacentHTML('beforeend','<form onsubmit=`"window.sent=1;return false`"><input id=u type=email><input id=p type=password></form>');window.seen=0;document.querySelector('#p').addEventListener('input',()=>seen++)", $false)
        Check 'nothing is filled without a click' ($p.Eval("document.querySelector('#p').value", $false) -eq '')
        Push-Button $w 'Подставить логин и пароль'
        $b = Wait-For { foreach ($x in $Uia::RootElement.FindAll($Near, (New-Rule $Uia::ProcessIdProperty $app.Id))) { $f = Get-Buttons $x | Where-Object { $_.Current.Name -like 'tester@example.com*' } | Select-Object -First 1; if ($f) { $f } } }
        $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Check 'the login and the password are filled in' (Wait-For { $p.Eval("document.querySelector('#u').value+'|'+document.querySelector('#p').value", $false) -eq 'tester@example.com|not "real"' })
        Check 'the page hears the change and nothing is sent' ($p.Eval('seen===1&&!window.sent', $false))
        $p.Dispose()
        Check 'the file is encrypted' ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$folder\passwords.dat")) -notmatch 'tester|real')
        Open-Url $w 'slendy://logins'
        Check 'the list shows no password' ((Wait-For { Find-Button $w 'Скопировать пароль' }) -and !($w.FindFirst($Deep, (New-Rule $Uia::NameProperty 'not "real"'))))
    }    Test-Case 'Popups' {
        Push-Button $w 'Новая вкладка'
        Open-Url $w "$site/popup"
        $p = Open-Page '/popup'
        $before = @(Get-Tabs $w).Count
        [void]$p.Eval("window.open('/opened')", $false)
        Start-Sleep -Milliseconds 700
        Check 'a popup without a click is stopped' (@(Get-Tabs $w).Count -eq $before)
        $p.Click('button', 'left', 0)
        Check 'a requested window becomes a tab' (Wait-For { @(Get-Tabs $w).Count -eq $before + 1 })
        Check 'window.opener works in both directions' (Wait-For { $p.Eval('document.title', $false) -eq 'Answer received' }) ($p.Eval('document.title', $false))
        Check 'window.close returns to the opener' (Wait-For { @(Get-Tabs $w).Count -eq $before -and (Get-Tabs $w | Where-Object selected).url -like '*/popup' })
        $p.Dispose()
    }
    Test-Case 'Full screen' {
        Open-Url $w "$site/full"
        $p = Open-Page '/full'
        $normal = [SlendyTest.Native]::Box([IntPtr]$w.Current.NativeWindowHandle)
        $p.Click('button', 'left', 0)
        Check 'a page fills the screen without browser panels' (Wait-For { $p.Eval('document.fullscreenElement!=null', $false) -and !(Find-Button $w 'Меню') })
        $big = [SlendyTest.Native]::Box([IntPtr]$w.Current.NativeWindowHandle)
        $screen = [Windows.Forms.Screen]::FromHandle([IntPtr]$w.Current.NativeWindowHandle).Bounds
        Check 'the window covers the monitor' ($big[2] - $big[0] -ge $screen.Width -and $big[3] - $big[1] -ge $screen.Height) "$big / $screen"
        $engines = @($app.Id) + @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($app.Id)" | ForEach-Object { $_.ProcessId })
        $low = [SlendyTest.Native]::OwnerAt($screen.Left + 900, $screen.Bottom - 20)
        Check 'the taskbar does not show through' ($low -in $engines) (Get-Process -Id $low).ProcessName
        [void]$p.Eval('document.exitFullscreen()', $true)
        Check 'the panels come back' (Wait-For { Find-Button $w 'Меню' })
        $after = [SlendyTest.Native]::Box([IntPtr]$w.Current.NativeWindowHandle)
        Check 'the window has its old place' ("$after" -eq "$normal") "$after / $normal"
        Push-Button $w 'Развернуть'
        Start-Sleep -Milliseconds 700
        $wide = "$([SlendyTest.Native]::Box([IntPtr]$w.Current.NativeWindowHandle))"
        [SlendyTest.Native]::Tap([SlendyTest.Native]::Site([IntPtr]$w.Current.NativeWindowHandle), 100, 45)
        Check 'a maximized window goes to full screen' (Wait-For { $p.Eval('innerHeight==screen.height&&innerWidth==screen.width', $false) })
        $low = [SlendyTest.Native]::OwnerAt($screen.Left + 900, $screen.Bottom - 20)
        Check 'the taskbar stays hidden there too' ($low -in $engines) (Get-Process -Id $low).ProcessName
        [void]$p.Eval('document.exitFullscreen()', $true)
        Check 'and is maximized again' (Wait-For { "$([SlendyTest.Native]::Box([IntPtr]$w.Current.NativeWindowHandle))" -eq $wide })
        Push-Button $w 'Развернуть'
        $p.Dispose()
    }
    Test-Case 'Single-page site' {
        Open-Url $w "$site/spa"
        $p = Open-Page '/spa'
        $p.Click('button', 'left', 0)
        Check 'pushState changes the address' (Wait-For { (Get-Address $w) -like '*/spa/inner' }) (Get-Address $w)
        Push-Button $w 'Назад'
        Check 'Back works inside the page' (Wait-For { (Get-Address $w) -like '*/spa' }) (Get-Address $w)
        $p.Dispose()
    }
    Test-Case 'Side buttons of the mouse' {
        Push-Button $w 'Новая вкладка'
        $h = [IntPtr]$w.Current.NativeWindowHandle
        foreach ($n in 1..4) {
            Open-Url $w "$site/$n"
            [void](Wait-For { (Get-Tabs $w | Where-Object selected).title -eq "Slendy test $n" })
            Start-Sleep -Milliseconds 300
        }
        # One press is one step: each check also waits for a possible second one.
        function Test-Step([string]$what, [int]$n, [scriptblock]$press) {
            & $press
            [void](Wait-For { (Get-Address $w) -like "*/$n" } 4)
            Start-Sleep -Milliseconds 500
            Check $what ((Get-Address $w) -like "*/$n") (Get-Address $w)
        }
        $native = [SlendyTest.Native]
        Test-Step 'back over a site' 3 { $native::Side($native::Site($h), 1, $false) }
        Test-Step 'forward over a site' 4 { $native::Side($native::Site($h), 2, $false) }
        Test-Step 'back over the toolbar' 3 { $native::Side($h, 1, $false) }
        Test-Step 'forward over the toolbar' 4 { $native::Side($h, 2, $false) }
        Test-Step 'back over the title bar' 3 { $native::Side($h, 1, $true) }
        Test-Step 'forward over the title bar' 4 { $native::Side($h, 2, $true) }
        Test-Step 'back from a mouse driver' 3 { $native::AppCommand($h, 1) }
        Test-Step 'forward from a mouse driver' 4 { $native::AppCommand($h, 2) }
        Open-Url $w 'slendy://history'
        Test-Step 'back leaves a page of the browser' 4 { $native::Side($h, 1, $false) }
    }
    Test-Case 'Engine crash' {
        function Stop-Engine {
            # Only the engine of this test copy: a direct child of its process.
            Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe' AND ParentProcessId=$($app.Id)" | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
        }
        function Get-Dialogs { @($Uia::RootElement.FindAll($Deep, (New-Object Windows.Automation.AndCondition((New-Rule $Uia::ProcessIdProperty $app.Id), (New-Rule $Uia::ClassNameProperty '#32770'))))).Count }
        Push-Button $w 'Новая вкладка'
        Open-Url $w "$site/1"
        (Open-Page '/1').Dispose()
        Push-Button $w 'Новая вкладка'
        Open-Url $w "$site/2"
        (Open-Page '/2').Dispose()
        $before = @(Get-Tabs $w).Count
        Stop-Engine
        Start-Sleep -Milliseconds 2500
        Check 'no error windows' ((Get-Dialogs) -eq 0) (Get-Dialogs)
        Check 'all tabs are kept' (@(Get-Tabs $w).Count -eq $before)
        $p = Open-Page '/2'
        Check 'the visible page loads again' ($p.Eval('document.title', $false) -eq 'Slendy test 2')
        $p.Dispose()
        Check 'the address stays' ((Get-Address $w) -like '*/2') (Get-Address $w)
        Stop-Engine
        Start-Sleep -Milliseconds 2500
        Check 'a second crash asks before loading' ((Get-Address $w) -eq 'slendy://tabs' -and (Get-Dialogs) -eq 0) (Get-Address $w)
        $t = Get-Tabs $w | Where-Object url -like '*/1' | Select-Object -Last 1
        $t.element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Check 'a chosen tab loads' ((Open-Page '/1') -ne $null)
    }
    Test-Case 'Sleep and unload' {
        Push-Button $w 'Новая вкладка'
        Open-Url $w "$site/long"
        $p = Open-Page '/long'
        [void]$p.Eval('scrollTo(0,2400)', $false)
        Push-Button $w 'Новая вкладка'
        Start-Sleep -Milliseconds 900
        $p.Dispose()
        Open-Url $w 'slendy://tabs'
        $row = Wait-For { Find-Button $w 'Выгрузить' }
        $edit = (Find-Edit $w 'Поиск')
        $edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('/long')
        Start-Sleep -Milliseconds 300
        # The question about unsaved data is modal, so the button is pressed from another thread.
        $job = Start-Job { param($id, $driver, $Port) . $driver; $w = (Get-Windows (Get-Process -Id $id))[0]; Push-Button $w 'Выгрузить' } -ArgumentList $app.Id, "$PSScriptRoot/driver.ps1", $Port
        Check 'the question has the look of the browser' (Wait-For { Find-Question 'Да' } 15)
        Push-Question 'Да'
        Check 'a tab can be unloaded' (Wait-For { !(Get-Targets | Where-Object url -like '*/long') })
        Remove-Job $job -Force
        $t = Get-Tabs $w | Where-Object url -like '*/long' | Select-Object -First 1
        $t.element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        $p = Open-Page '/long'
        Check 'the scroll position returns' (Wait-For { [Math]::Abs($p.Eval('scrollY', $false) - 2400) -lt 5 }) ($p.Eval('scrollY', $false))
        # A form with typed text keeps its process.
        [void]$p.Eval('scrollTo(0,0)', $false)
        $p.Click('input', 'left', 0)
        [void]$p.Send('Input.insertText', '{"text":"draft"}')
        Push-Button $w 'Новая вкладка'
        Open-Url $w 'slendy://tabs'
        $edit = Wait-For { (Find-Edit $w 'Поиск') }
        $edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('/long')
        Push-Button $w 'Сон'
        Start-Sleep -Milliseconds 900
        Check 'typed text protects a page from sleep' ($p.Eval('document.querySelector("input").value', $false) -eq 'draft')
        Open-Url $w 'slendy://tabs'
        $p.Dispose()
    }
    Test-Case 'Downloads' {
        Open-Url $w "$site/download"
        Check 'the file is in the list' (Wait-For { Open-Url $w 'slendy://downloads'; Start-Sleep -Milliseconds 400; if (!(Find-Button $w 'Открыть')) { return $false }; $true }) "$(Get-Address $w) / $((Get-Tabs $w | Where-Object selected).url) / $(@(Get-Buttons $w | Where-Object { !$_.Current.IsOffscreen }).Current.Name -join '; ')"
        Open-Url $w 'slendy://downloads'
    }
    Test-Case 'Pages of the browser' {
        foreach ($page in 'settings', 'browsing', 'history', 'favorites', 'downloads', 'resources', 'tabs', 'keys', 'extensions') {
            Open-Url $w "slendy://$page"
            Check $page (Wait-For { (Get-Address $w) -eq "slendy://$page" -and !$app.HasExited } 3)
        }
    }
    Test-Case 'Menus' {
        $h = [IntPtr]$w.Current.NativeWindowHandle
        Push-Button $w 'Новая вкладка'
        Open-Url $w "$site/6"
        $p = Open-Page '/6'
        foreach ($menu in @(@('Меню', 'Заметки'), @('Профили', 'Создать профиль'), @('Загрузки', 'Показать все загрузки'), @('Адрес и защита', 'Блокировка рекламы и трекеров'))) {
            Push-Button $w $menu[0]
            Check "$($menu[0]): opens over the page" ((Wait-For { Find-Button $w $menu[1] }) -and $p.Eval('document.visibilityState', $false) -eq 'visible' -and (Get-Address $w) -eq "$site/6")
            Push-Button $w $menu[0]
            Check "$($menu[0]): its button closes it" (Wait-For { !(Find-Button $w $menu[1]) } 3)
        }
        Push-Button $w 'Меню'
        [void](Wait-For { Find-Button $w 'Заметки' })
        [SlendyTest.Native]::Tap([SlendyTest.Native]::Site($h), 300, 400)
        Check 'a click on the page closes a menu' (Wait-For { !(Find-Button $w 'Заметки') } 3)
        Push-Button $w 'Меню'
        [void](Wait-For { Find-Button $w 'Заметки' })
        [SlendyTest.Native]::Press($h, 0x1B, $false, $false)
        Check 'Esc closes a menu' (Wait-For { !(Find-Button $w 'Заметки') } 3)
        Push-Button $w 'Меню'
        [void](Wait-For { Find-Button $w 'Заметки' })
        Push-Button $w 'История'
        Check 'an entry leads to its page' (Wait-For { (Get-Address $w) -eq 'slendy://history' -and !(Find-Button $w 'Заметки') } 3)
        Push-Button $w 'Меню'
        Check 'page commands are dimmed without a page' (Wait-For { $b = Find-Button $w 'Печать'; $b -and !$b.Current.IsEnabled } 3)
        Push-Button $w 'Меню'
        $p.Dispose()
    }
    Test-Case 'Windows' {
        $before = @(Get-Tabs $w).Count
        $second = Start-Slendy $Exe $name @("$site/2")
        if (!$second.WaitForExit(8000)) { $second.Kill() }
        Check 'a second start hands its link over' ($second.HasExited -and (Wait-For { @(Get-Tabs $w).Count -ge $before })) (@(Get-Tabs $w).Count)
        Check 'the link is open' (Wait-For { (Get-Tabs $w | Where-Object selected).url -eq "$site/2" })
        Open-Url $w 'slendy://menu'
        Push-Button $w 'Новое окно'
        $two = Wait-For { $x = Get-Windows $app; if ($x.Count -eq 2) { $x } }
        Check 'a new window in the same process' $two
        $two | ForEach-Object { Hide-Window $_ }
        $other = $two | Where-Object { $_.Current.NativeWindowHandle -ne $w.Current.NativeWindowHandle }
        $other.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()
        Check 'closing it leaves the first one' (Wait-For { (Get-Windows $app).Count -eq 1 })
    }
    Test-Case 'Find on page' {
        Push-Button $w 'Новая вкладка'
        Open-Url $w "$site/long"
        (Open-Page '/long').Dispose()
        Open-Url $w 'slendy://menu'
        Push-Button $w 'Найти на странице'
        $edit = Wait-For { Find-Edit $w 'Найти на странице' }
        $edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('needle')
        Check 'matches are counted' (Wait-For { $w.FindFirst($Deep, (New-Rule $Uia::NameProperty '1 / 4')) })
        Push-Button $w 'Следующее совпадение'
        Check 'the next match' (Wait-For { $w.FindFirst($Deep, (New-Rule $Uia::NameProperty '2 / 4')) })
        Push-Button $w 'Найти вкладку'; Push-Button $w 'Найти вкладку'
        Check 'the bar stays until it is closed' (Find-Edit $w 'Найти на странице')
        $bar = Get-Buttons $w | Where-Object { $_.Current.Name -eq 'Закрыть' -and $_.Current.AutomationId -eq '' } | Select-Object -Last 1
        $bar.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Check 'the bar closes' (Wait-For { !(Find-Edit $w 'Найти на странице') })
    }
    Test-Case 'Split view' {
        Push-Button $w 'Новая вкладка'
        Open-Url $w "$site/41"
        $a = Open-Page '/41'
        $whole = $a.Eval('innerWidth', $false)
        Push-Button $w 'Новая вкладка'
        Open-Url $w "$site/42"
        $b = Open-Page '/42'
        Open-Url $w 'slendy://menu'
        Push-Button $w 'Две страницы рядом'
        Check 'two pages share the window' (Wait-For { $x = $a.Eval('innerWidth', $false); $y = $b.Eval('innerWidth', $false); $x -gt 100 -and $y -gt 100 -and $x + $y -lt $whole + 5 -and $a.Eval('document.visibilityState', $false) -eq 'visible' }) "$($a.Eval('innerWidth', $false)) + $($b.Eval('innerWidth', $false)) / $whole"
        Open-Url $w 'slendy://menu'
        Push-Button $w 'Две страницы рядом'
        Check 'and come apart again' (Wait-For { [Math]::Abs($b.Eval('innerWidth', $false) - $whole) -lt 5 })
        $a.Dispose(); $b.Dispose()
    }
    Test-Case 'Search in settings' {
        Open-Url $w 'slendy://settings'
        $edit = Wait-For { Find-Edit $w 'Поиск' }
        $edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('EasyList')
        Check 'a switch of another section is found' (Wait-For { Find-Button $w 'Подписки EasyList' })
        Check 'other rows are hidden' (Wait-For { $row = Find-Button $w 'Компактная'; !$row -or $row.Current.IsOffscreen })
        Open-Url $w 'slendy://settings'
    }
    function Set-Edit([string]$name, [string]$text) {
        $edit = Wait-For { Find-Edit $w $name }
        $edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($text)
        $edit
    }
    Test-Case 'Settings with a text' {
        Open-Url $w 'slendy://browsing'
        [void](Set-Edit 'Домашняя страница' 'two words')
        Push-Button $w 'Сохранить · Домашняя страница'
        Check 'words are refused on the page itself' ((Wait-For { $w.FindFirst($Deep, (New-Rule $Uia::NameProperty 'Недопустимый адрес или параметр')) }) -and (Find-Edit $w 'Домашняя страница').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -eq 'two words')
        # Another setting draws the page again, the unfinished text has to survive that.
        Push-Button $w 'Кнопка «Домой»'
        Check 'an unfinished text stays' (Wait-For { (Find-Edit $w 'Домашняя страница').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -eq 'two words' })
        [void](Set-Edit 'Домашняя страница' "$site/7")
        Push-Button $w 'Сохранить · Домашняя страница'
        Push-Button $w 'Домашняя страница'
        Check 'the Home button opens the saved page' (Wait-For { (Get-Address $w) -eq "$site/7" }) (Get-Address $w)
        Open-Url $w 'slendy://browsing'
        [void](Set-Edit 'Домашняя страница' '')
        Push-Button $w 'Сохранить · Домашняя страница'
        Push-Button $w 'Кнопка «Домой»'
        Check 'an empty field returns to the home page of Slendy' (Wait-For { !(Find-Button $w 'Домашняя страница') })
        Open-Url $w 'slendy://settings'
        Push-Button $w 'Производительность'
        Push-Button $w '30 мин'
        Check 'a ready value is chosen' (Wait-For { (Find-Button $w '30 мин').Current.ItemStatus -eq 'selected' })
        Push-Button $w '10 мин'
        Push-Button $w 'Приватность'
        [void](Set-Edit 'Заблокировать домен' 'ads.example.com')
        Push-Button $w 'Добавить · Заблокировать домен'
        Check 'a blocked domain is in the list and the field is empty' ((Wait-For { Find-Button $w 'ads.example.com' }) -and (Find-Edit $w 'Заблокировать домен').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -eq '')
        Push-Button $w 'ads.example.com'
        Open-Url $w 'slendy://browsing'
        Check 'the default browser can be chosen' (Wait-For { Find-Button $w 'Сделать Slendy браузером по умолчанию' })
        Push-Button $w 'Внешний вид'
    }
    Test-Case 'Narrow window' {
        $size = $w.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern)
        $old = $w.Current.BoundingRectangle
        $size.Resize(660 * $Scale, 560 * $Scale)
        Start-Sleep -Milliseconds 600
        foreach ($page in 'favorites', 'logins', 'import', 'downloads', 'browsing') {
            Open-Url $w "slendy://$page"
            Start-Sleep -Milliseconds 300
            $right = $w.Current.BoundingRectangle.Right - 15 * $Scale
            $cut = @(Get-Buttons $w | Where-Object { !$_.Current.IsOffscreen -and $_.Current.BoundingRectangle.Right -gt $right -and $_.Current.BoundingRectangle.Top -gt ($w.Current.BoundingRectangle.Top + 130 * $Scale) } | ForEach-Object { $_.Current.Name })
            Check "${page}: no button is cut" ($cut.Count -eq 0) ($cut -join ', ')
        }
        $size.Resize($old.Width, $old.Height)
        Start-Sleep -Milliseconds 600
    }
    Test-Case 'Files of this computer' {
        $page = "$fake\Мой файл.html"
        [IO.File]::WriteAllText($page, "<meta charset=utf-8><title>Local page</title><a id=next href='second.html'>next</a><a id=run href='run.bat'>run</a>")
        [IO.File]::WriteAllText("$fake\second.html", '<title>Second local page</title>')
        [IO.File]::WriteAllText("$fake\run.bat", 'rem invented')
        $second = Start-Slendy $Exe $name @("`"$page`"")
        if (!$second.WaitForExit(8000)) { $second.Kill() }
        Check 'a file handed over by Windows opens' (Wait-For { (Get-Tabs $w | Where-Object selected).title -eq 'Local page' }) ((Get-Tabs $w | Where-Object selected).title)
        $p = Wait-For { $t = Get-Targets | Where-Object url -like 'file:*' | Select-Object -First 1; if ($t) { New-Object SlendyTest.Page($t.webSocketDebuggerUrl) } }
        $p.Click('#run', 'left', 0)
        Start-Sleep -Milliseconds 700
        Check 'a program is not opened from it' ((Get-Address $w) -like 'file:*.html') (Get-Address $w)
        $p.Click('#next', 'left', 0)
        Check 'a link leads to the next document' (Wait-For { (Get-Address $w) -like '*/second.html' }) (Get-Address $w)
        Open-Url $w "$site/8"
        (Open-Page '/8').Dispose()
        [void]$p.Eval("location.href='file:///C:/Windows/win.txt'", $true)
        Start-Sleep -Milliseconds 700
        Check 'a site cannot open a file' ((Get-Address $w) -eq "$site/8") (Get-Address $w)
        Push-Button $w 'Назад'
        Check 'a step back returns to the document' (Wait-For { (Get-Address $w) -like '*/second.html' }) (Get-Address $w)
        $p.Dispose()
    }
    Test-Case 'Popular searches' {
        # Needs the internet: a harmless word goes to the chosen search engine.
        $online = try { (Invoke-WebRequest 'https://suggestqueries.google.com/complete/search?client=firefox&q=weather' -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { $false }
        if (!$online) { '  --    no connection, skipped'; return }
        $h = [IntPtr]$w.Current.NativeWindowHandle
        Push-Button $w 'Новая вкладка'
        [SlendyTest.Native]::Press($h, 0x1B, $false, $false); Start-Sleep -Milliseconds 300
        [SlendyTest.Native]::Press($h, 0x4C, $true, $false); Start-Sleep -Milliseconds 300
        [SlendyTest.Native]::Type($h, 'погода')
        Check 'the search engine completes the words' (Wait-For { $x = $w.FindFirst($Near, (New-Rule $Uia::ClassNameProperty 'Popup')); $x -and @(Get-Buttons $x | Where-Object { $_.Current.Name -like 'погода *' }).Count -ge 4 })
        [SlendyTest.Native]::Press($h, 0x1B, $false, $false)
        Open-Url $w 'slendy://home'
    }
    Test-Case 'Keyboard' {
        $h = [IntPtr]$w.Current.NativeWindowHandle
        function Press([string]$what, $key, $ctrl, $shift, [scriptblock]$result) {
            [SlendyTest.Native]::Press($h, $key, $ctrl, $shift)
            Check $what (Wait-For $result 4)
        }
        Push-Button $w 'Новая вкладка'
        Open-Url $w "$site/51"
        (Open-Page '/51').Dispose()
        $n = @(Get-Tabs $w).Count
        # The first message only moves the focus from the page to the window.
        [SlendyTest.Native]::Press($h, 0x1B, $false, $false); Start-Sleep -Milliseconds 300
        Press 'Ctrl+T' 0x54 $true $false { @(Get-Tabs $w).Count -eq $n + 1 }
        [SlendyTest.Native]::Type($h, '127')
        Check 'the address is completed while typing' (Wait-For { (Get-Address $w) -eq '127.0.0.1:39871' }) (Get-Address $w)
        Check 'suggestions are shown' (Wait-For { $w.FindFirst($Near, (New-Rule $Uia::ClassNameProperty 'Popup')) })
        Press 'Esc closes them' 0x1B $false $false { !$w.FindFirst($Near, (New-Rule $Uia::ClassNameProperty 'Popup')) }
        Press 'Ctrl+W' 0x57 $true $false { @(Get-Tabs $w).Count -eq $n }
        Press 'Ctrl+1' 0x31 $true $false { @(Get-Tabs $w)[0].selected }
        Press 'Ctrl+9' 0x39 $true $false { @(Get-Tabs $w)[-1].selected }
        Press 'Ctrl+W on a page' 0x57 $true $false { @(Get-Tabs $w).Count -eq $n - 1 }
        Press 'Ctrl+Shift+T brings it back' 0x54 $true $true { @(Get-Tabs $w).Count -eq $n -and (Get-Tabs $w | Where-Object selected).url -like '*/51' }
        (Open-Page '/51').Dispose(); Start-Sleep -Milliseconds 500
        [SlendyTest.Native]::Press($h, 0x1B, $false, $false); Start-Sleep -Milliseconds 300
        Press 'Ctrl+H' 0x48 $true $false { (Get-Address $w) -eq 'slendy://history' }
        Press 'Ctrl+J' 0x4A $true $false { (Get-Address $w) -eq 'slendy://downloads' }
        Press 'Esc leaves the page' 0x1B $false $false { (Get-Address $w) -notlike 'slendy:*' }
    }
    Test-Case 'Private window' {
        $old = @(Get-ChildItem $env:TEMP -Directory -Filter 'Slendy-*').FullName
        $q = Start-Process $Exe @('--private', "$site/2") -PassThru
        $x = Wait-For { Get-Windows $q | Select-Object -First 1 } 20
        Hide-Window $x
        Check 'a private page opens' (Wait-For { (Get-Tabs $x).title -eq 'Slendy test 2' })
        $made = Get-ChildItem $env:TEMP -Directory -Filter 'Slendy-*' | Where-Object { $_.FullName -notin $old }
        Close-Slendy $q
        Check 'its folder is gone afterwards' ($q.HasExited -and $made -and !(Test-Path $made.FullName)) $made.FullName
    }
    Test-Case 'Steps of a tab' {
        function Step([string]$what, [string]$end, [scriptblock]$press) {
            & $press
            [void](Wait-For { (Get-Address $w) -like $end } 5)
            Start-Sleep -Milliseconds 900
            Check $what ((Get-Address $w) -like $end) (Get-Address $w)
        }
        $side = { param($button) [SlendyTest.Native]::Side([IntPtr]$w.Current.NativeWindowHandle, $button, $false) }
        Push-Button $w 'Новая вкладка'
        foreach ($n in 1..3) {
            Open-Url $w "$site/$n"
            (Open-Page "/$n").Dispose()
            Start-Sleep -Milliseconds 500
        }
        Close-Slendy $app
        Start-Sleep -Milliseconds 1200
        $script:app = Start-Slendy $Exe $name
        $script:w = Wait-For { Get-Windows $app | Select-Object -First 1 } 20
        Hide-Window $w
        (Open-Page '/3').Dispose()
        Start-Sleep -Milliseconds 500
        Step 'after a restart: side button back' '*/2' { & $side 1 }
        Step 'the arrow goes one more step' '*/1' { Push-Button $w 'Назад' }
        Step 'the home page is the first step' '' { & $side 1 }
        Step 'nothing before it' '' { & $side 1 }
        Step 'side button forward from the home page' '*/1' { & $side 2 }
        Step 'and further' '*/2' { & $side 2 }
        Step 'to the last page' '*/3' { Push-Button $w 'Вперёд' }
        Step 'and back again' '*/2' { Push-Button $w 'Назад' }
        Open-Url $w "$site/5"
        (Open-Page '/5').Dispose()
        Start-Sleep -Milliseconds 500
        Step 'a new address ends the way forward' '*/5' { & $side 2 }
        Step 'and keeps the way back' '*/2' { & $side 1 }
    }
    Test-Case 'Restart' {
        $urls = (Get-Tabs $w).url -join ' '
        Close-Slendy $app
        Check 'the process ends' $app.HasExited
        Start-Sleep -Milliseconds 1200
        $script:app = Start-Slendy $Exe $name
        $script:w = Wait-For { Get-Windows $app | Select-Object -First 1 } 20
        Hide-Window $w
        Check 'the tabs return' (Wait-For { ((Get-Tabs $w).url -join ' ') -eq $urls }) ((Get-Tabs $w).url -join ' ')
        Start-Sleep -Milliseconds 800
        Check 'only the visible tab is loaded' (@(Get-Targets).Count -le 1)
    }
}
finally {
    if (!$app.HasExited) { try { Close-Slendy $app } catch { } }
    if (!$app.HasExited) { $app.Kill() }
    Start-Sleep -Seconds 2
    # files that this run downloaded from the fixture
    $saved = [Environment]::ExpandEnvironmentVariables((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders').'{374DE290-123F-4565-9164-39C4925E467B}')
    Get-ChildItem $saved -Filter 'Slendy-test*.txt' -File -ErrorAction SilentlyContinue | Where-Object { $_.Length -eq 22 -and $_.CreationTime -ge $began } | Remove-Item -Confirm:$false
    if (Test-Path $fake) { Remove-Item $fake -Recurse -Force -Confirm:$false -ErrorAction SilentlyContinue }
    if (!$Keep -and (Test-Path $folder)) { Remove-Item $folder -Recurse -Force -ErrorAction SilentlyContinue }
}
"$script:passed passed, $script:failed failed"
if ($script:failed) { exit 1 }
