# Apache + HTTPS + LAMP na bkala.local (Debian 13) — kroki po kolei

Konwencje: root, bez sudo, pliki edytowane w mcedit (F2 = zapis, F10 = wyjście).
Hasła (środowisko ćwiczeniowe, jak w PDF): MariaDB root = r, uz_galeria = u, /lista admin = a, www-admin = w.

## Stan wyjściowy (wykonane)
- A. DNS: dopisane rekordy www, galeria, pobierz (+ poprawiona ścieżka strefy w named.conf)
- B. Zainstalowane: apache2, mariadb-server, php, php-mysql, libapache2-mod-php, php-gd, apache2-utils

## 1. Kontrola przed dalszymi krokami
```bash
for h in bkala.local www.bkala.local galeria.bkala.local pobierz.bkala.local mail.bkala.local; do echo -n "$h -> "; getent hosts $h || echo brak; done
a2query -M
php -v | head -1
systemctl is-active apache2 mariadb named
```
Oczekiwane: wszystkie nazwy -> 192.168.1.150, MPM = prefork, usługi `active`.

## 2. Certyfikat z pełnym SAN
Plik rozszerzeń:
```bash
mcedit /root/san.ext
```
```
basicConstraints=CA:FALSE
keyUsage=digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=DNS:bkala.local,DNS:www.bkala.local,DNS:galeria.bkala.local,DNS:pobierz.bkala.local,DNS:mail.bkala.local,DNS:debian
```
Generowanie (stary certyfikat zostaje w kopii):
```bash
cp -a /etc/ssl/certs/bkala.local.crt /etc/ssl/certs/bkala.local.crt.bak-$(date +%F)
openssl req -new -key /etc/ssl/private/bkala.local.key -subj "/CN=bkala.local" -out /root/bkala.local.csr
openssl x509 -req -in /root/bkala.local.csr -CA /etc/ssl/certs/cacert.pem -CAkey /etc/ssl/private/cakey.pem -CAcreateserial -days 360 -sha256 -extfile /root/san.ext -out /etc/ssl/certs/bkala.local.crt
openssl verify -CAfile /etc/ssl/certs/cacert.pem /etc/ssl/certs/bkala.local.crt
openssl x509 -in /etc/ssl/certs/bkala.local.crt -noout -ext subjectAltName
```
Oczekiwane: `OK` i SAN z 6 nazwami.

## 3. Katalogi i hasło do /lista
```bash
mkdir -p /var/www/lista /var/www/galeria /home/ftp/pub
htpasswd -bc /var/www/lista/.hthasla admin a
```

## 4. Strony testowe (każdy plik w mcedit)
```bash
mcedit /var/www/index.html
```
```
<h1>www.bkala.local</h1>
```
```bash
mcedit /var/www/lista/index.html
```
```
<h1>Lista (chroniona)</h1>
```
```bash
mcedit /home/ftp/pub/index.html
```
```
<h1>Pobierz</h1>
```
```bash
mcedit /var/www/galeria/info.php
```
```
<?php phpinfo();
```

## 5. Konfiguracja Apache (pliki w mcedit)
```bash
mcedit /etc/apache2/conf-available/servername.conf
```
```
ServerName www_bank
```
```bash
mcedit /etc/apache2/conf-available/lista-auth.conf
```
```
<Directory /var/www/lista>
    AuthType Basic
    AuthName "Nalezy sie zalogowac"
    AuthUserFile /var/www/lista/.hthasla
    Require valid-user
</Directory>
```
```bash
mcedit /etc/apache2/sites-available/bkala.local.conf
```
```
# --- HTTP: przekierowanie na HTTPS ---
<VirtualHost *:80>
    ServerName www.bkala.local
    ServerAlias bkala.local galeria.bkala.local pobierz.bkala.local
    Redirect permanent / https://www.bkala.local/
</VirtualHost>

# --- HTTPS ---
<VirtualHost *:443>
    ServerName bkala.local
    ServerAlias www.bkala.local
    DocumentRoot /var/www
    SSLEngine on
    SSLCertificateFile    /etc/ssl/certs/bkala.local.crt
    SSLCertificateKeyFile /etc/ssl/private/bkala.local.key
    <Directory /var/www>
        Require all granted
    </Directory>
</VirtualHost>

<VirtualHost *:443>
    ServerName galeria.bkala.local
    DocumentRoot /var/www/galeria
    SSLEngine on
    SSLCertificateFile    /etc/ssl/certs/bkala.local.crt
    SSLCertificateKeyFile /etc/ssl/private/bkala.local.key
    <Directory /var/www/galeria>
        Require all granted
    </Directory>
</VirtualHost>

<VirtualHost *:443>
    ServerName pobierz.bkala.local
    DocumentRoot /home/ftp/pub
    SSLEngine on
    SSLCertificateFile    /etc/ssl/certs/bkala.local.crt
    SSLCertificateKeyFile /etc/ssl/private/bkala.local.key
    <Directory /home/ftp/pub>
        Options +Indexes
        Require all granted
    </Directory>
</VirtualHost>
```

## 6. Włączenie i start
```bash
a2enconf servername lista-auth
a2enmod ssl
a2ensite bkala.local.conf
chown -R www-data:www-data /var/www
chmod -R 775 /var/www
apache2ctl configtest && systemctl enable --now apache2 && systemctl restart apache2
systemctl reload postfix; systemctl restart dovecot
```
(Opcjonalnie, osobno: `a2dissite 000-default` — wyłącza domyślną stronę.)

## 7. Baza danych
```bash
mcedit /root/galeria.sql
```
```
ALTER USER 'root'@'localhost' IDENTIFIED VIA mysql_native_password USING PASSWORD('r');
CREATE DATABASE IF NOT EXISTS galeria;
CREATE USER IF NOT EXISTS 'uz_galeria'@'localhost' IDENTIFIED BY 'u';
GRANT ALL PRIVILEGES ON galeria.* TO 'uz_galeria'@'localhost';
FLUSH PRIVILEGES;
```
```bash
mariadb < /root/galeria.sql
mariadb -h localhost -u root -pr -e "SHOW DATABASES;"
mariadb -u uz_galeria -pu galeria -e "SELECT 1;"
```

## 8. FTP dla www-admin (ProFTPD)
Instalacja (tryb standalone, bez pytań) i użytkownik:
```bash
DEBIAN_FRONTEND=noninteractive apt-get install -y proftpd-basic
id www-admin >/dev/null 2>&1 || adduser --disabled-password --gecos "" www-admin
echo "www-admin:w" | chpasswd
adduser www-admin www-data
grep -q '^/bin/bash$' /etc/shells && echo "shell OK"
ls /etc/proftpd/conf.d/ && grep -n "conf.d" /etc/proftpd/proftpd.conf
```
Konfiguracja w OSOBNYM pliku (proftpd.conf nie jest ruszany — Debian dołącza conf.d/*.conf):
```bash
mcedit /etc/proftpd/conf.d/www-admin.conf
```
Treść:
```
<Anonymous /var/www>
   User               www-admin
   Group              www-data
   RequireValidShell  on
   MaxClients         10
   AnonRequirePassword On
   <Directory /var/www>
     <Limit READ WRITE DIRS>
       AllowAll
     </Limit>
   </Directory>
</Anonymous>
```
Start i test:
```bash
proftpd -t && systemctl enable --now proftpd && systemctl restart proftpd
ss -tlnp | grep ':21\s'
curl -s -u www-admin:w ftp://127.0.0.1/ | head
```
Oczekiwane: `proftpd -t` bez błędów, port 21 nasłuchuje, curl wypisuje zawartość /var/www.
Z Windowsa: FileZilla/WinSCP (protokół FTP, host 192.168.1.150, login www-admin, hasło w) albo `ftp 192.168.1.150`.
Uwaga: FTP przesyła hasło jawnie — tylko do sieci lokalnej/ćwiczeń. Jeśli curl da błąd logowania, zajrzyj: `journalctl -u proftpd -n 30`.

## 9. Testy na serwerze
```bash
curl -s --cacert /etc/ssl/certs/cacert.pem https://www.bkala.local/ | head -3
curl -s --cacert /etc/ssl/certs/cacert.pem -o /dev/null -w "lista bez hasla: %{http_code}\n" https://www.bkala.local/lista/
curl -s --cacert /etc/ssl/certs/cacert.pem -u admin:a -o /dev/null -w "lista z haslem: %{http_code}\n" https://www.bkala.local/lista/
curl -s --cacert /etc/ssl/certs/cacert.pem https://galeria.bkala.local/info.php | grep -o "PHP Version [0-9.]*" | head -1
curl -s --cacert /etc/ssl/certs/cacert.pem https://pobierz.bkala.local/ | head -3
curl -sI http://www.bkala.local | head -3
rm /var/www/galeria/info.php
```
Oczekiwane: lista bez hasła 401, z hasłem 200, wersja PHP, http -> 301 na https.

## 10. Galeria
Skrypt galerii (od prowadzącego) wgraj do /var/www/galeria (FTP www-admin lub scp).
W konfiguracji skryptu: baza `galeria`, użytkownik `uz_galeria`, hasło `u`, host `localhost`.
Po wgraniu: `chown -R www-data:www-data /var/www/galeria`.

## 11. Windows (PowerShell jako administrator)
```powershell
scp root@192.168.1.150:/etc/ssl/certs/cacert.pem $env:USERPROFILE\Desktop\cacert.crt
certutil -addstore -f Root $env:USERPROFILE\Desktop\cacert.crt
Add-Content C:\Windows\System32\drivers\etc\hosts "192.168.1.150 www.bkala.local bkala.local galeria.bkala.local pobierz.bkala.local"
Test-NetConnection www.bkala.local -Port 443
```
Wpis w `hosts` tylko jeśli Windows nie używa DNS serwera. Firefox: import CA osobno (Ustawienia -> Certyfikaty -> Importuj).
Sprawdź w przeglądarce: http://www.bkala.local (przekierowanie), https://www.bkala.local/lista (hasło admin/a), https://galeria.bkala.local, https://pobierz.bkala.local.

---
# CZĘŚĆ 2 (WWW_2.pdf): blokowanie dostępu, strony błędów, przyjazne linki

SSL/TLS z WWW_2 już zrobione (własne CA, krok 2) — pomijamy; klucz bez hasła 1234, bo używają go też Postfix i Dovecot.
Apache 2.4: zamiast order/allow/deny jest `Require ip`. Blokowany adres = serwer (192.168.1.150), więc test działa z samego serwera.

## 12. Pliki do testów
```bash
mkdir -p /var/www/images /var/www/err /home/ftp/pub/inne
touch /home/ftp/pub/pub1.txt /home/ftp/pub/pub2.txt
echo "obrazek" > /var/www/images/obraz.txt
```

## 13. Blokowanie dostępu
Najpierw zmiana w vhoście pobierz (blok `<Directory /home/ftp/pub>`):
```bash
mcedit /etc/apache2/sites-available/bkala.local.conf
```
Zamień blok `<Directory /home/ftp/pub>` w hoście pobierz.bkala.local na:
```
    <Directory /home/ftp/pub>
        Options +Indexes
        <RequireAll>
            Require all granted
            Require not ip 192.168.1.150
        </RequireAll>
    </Directory>
```
Reszta reguł w osobnym pliku:
```bash
mcedit /etc/apache2/conf-available/blokady.conf
```
```
<Files "*.txt">
    <RequireAll>
        Require all granted
        Require not ip 192.168.1.150
    </RequireAll>
</Files>

<Directory /var/www/images/>
    Options -Indexes
</Directory>
```
```bash
a2enconf blokady
```

## 14. Strony błędów 401 / 403 / 404
Strony w /var/www/err (każda w mcedit):
```bash
mcedit /var/www/err/401.html
```
```
<!DOCTYPE html><html lang="pl"><head><meta charset="utf-8"><title>401</title></head>
<body style="text-align:center;font-family:sans-serif"><h1>Nieautoryzowany dostep</h1><h2>blad 401</h2></body></html>
```
```bash
mcedit /var/www/err/403.html
```
```
<!DOCTYPE html><html lang="pl"><head><meta charset="utf-8"><title>403</title></head>
<body style="text-align:center;font-family:sans-serif"><h1>Odmowa dostepu.</h1><h2>blad 403</h2></body></html>
```
```bash
mcedit /var/www/err/404.html
```
```
<!DOCTYPE html><html lang="pl"><head><meta charset="utf-8"><title>404</title></head>
<body style="text-align:center;font-family:sans-serif"><h1>Strona nie odnaleziona.</h1><h2>blad 404</h2></body></html>
```
Alias i ErrorDocument:
```bash
mcedit /etc/apache2/conf-available/bledy.conf
```
```
Alias /err/ /var/www/err/
ErrorDocument 401 /err/401.html
ErrorDocument 403 /err/403.html
ErrorDocument 404 /err/404.html
```
```bash
a2enconf bledy
```

## 15. Przyjazne linki (mod_rewrite)
Skrypt testowy:
```bash
mcedit /var/www/rewrite_test.php
```
```
<?php
function p($k) { return (isset($_GET[$k]) && $_GET[$k] !== '') ? htmlspecialchars($_GET[$k]) : null; }
$imie = p('imie'); $nazwisko = p('nazwisko'); $miasto = p('miasto');
if ($imie === null && $nazwisko === null && $miasto === null) { echo "Brakuje parametrow"; exit; }
echo "imie: " . ($imie ?? 'PUSTE') . "<br>\n";
echo "nazwisko: " . ($nazwisko ?? 'PUSTE') . "<br>\n";
echo "miasto: " . ($miasto ?? 'PUSTE') . "<br>\n";
```
Reguły:
```bash
mcedit /etc/apache2/conf-available/rewrite-dane.conf
```
```
<Directory /var/www>
    RewriteEngine On
    RewriteRule ^dane$ rewrite_test.php [L]
    RewriteRule ^dane-([^-]+)$ rewrite_test.php?imie=$1 [L]
    RewriteRule ^dane-([^-]+)-([^-]+)$ rewrite_test.php?imie=$1&nazwisko=$2 [L]
    RewriteRule ^dane-([^-]+)-([^-]+)-([^-]+)$ rewrite_test.php?imie=$1&nazwisko=$2&miasto=$3 [L]
</Directory>
```

## 16. Włączenie
```bash
a2enmod rewrite
a2enconf rewrite-dane
chown -R www-data:www-data /var/www /home/ftp/pub
apache2ctl configtest && systemctl restart apache2
```

## 17. Testy
Na serwerze (źródłowy IP = 192.168.1.150, czyli ten zablokowany):
```bash
C="--cacert /etc/ssl/certs/cacert.pem"
curl -s $C -o /dev/null -w "pobierz (zablokowany IP): %{http_code}\n" https://pobierz.bkala.local/
curl -s $C https://pobierz.bkala.local/ | grep -o "Odmowa dostepu"
curl -s $C -o /dev/null -w "images/ (brak listingu): %{http_code}\n" https://www.bkala.local/images/
curl -s $C https://www.bkala.local/strona | grep -o "blad 404"
curl -s $C https://www.bkala.local/lista/ | grep -o "blad 401"
curl -s $C "https://www.bkala.local/rewrite_test.php?imie=Jan&nazwisko=Kowalski&miasto=Myslowice"
curl -s $C https://www.bkala.local/dane-Jan-Kowalski-Myslowice
curl -s $C https://www.bkala.local/dane-Jan-Kowalski
curl -s $C https://www.bkala.local/dane-Jan
curl -s $C https://www.bkala.local/dane
```
Oczekiwane: 403 + "Odmowa dostepu", 403 dla images/, "blad 404", "blad 401", dwa identyczne wyniki (imie/nazwisko/miasto), potem PUSTE dla brakujących pól i "Brakuje parametrow" dla /dane.

Z Windowsa (po wpisie w hosts, IP Windowsa różny od 192.168.1.150 → dostęp jest):
- https://pobierz.bkala.local/ — lista z `inne/`, bez plików .txt (ukryte)
- https://www.bkala.local/dane-Jan-Kowalski-Myslowice, /dane-Jan, /dane, /strona (404), /images/ (403)
Przez sam IP działają: https://192.168.1.150/dane-Jan-Kowalski, /strona, /images/.

Wycofanie blokad po testach: `a2disconf blokady && systemctl reload apache2` (i usuń `Require not ip` z vhosta pobierz).
