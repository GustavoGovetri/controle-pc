#!/usr/bin/env bash
# Instala o Controle PC para o usuário atual. Para remover: ./instalar.sh --remover
set -euo pipefail
cd "$(dirname "$(readlink -f "$0")")"

pasta="$HOME/.local/lib/controle-pc"
atalho="${XDG_DATA_HOME:-$HOME/.local/share}/applications/controle-pc.desktop"
icone="${XDG_DATA_HOME:-$HOME/.local/share}/icons/hicolor/256x256/apps/controle-pc.png"
config="${XDG_CONFIG_HOME:-$HOME/.config}/ControlePC/config.json"
inicio="${XDG_CONFIG_HOME:-$HOME/.config}/autostart/controle-pc.desktop"
regra=/etc/udev/rules.d/70-controle-pc.rules
modulo=/etc/modules-load.d/controle-pc.conf
redes=(192.168.0.0/16 10.0.0.0/8 172.16.0.0/12)

if [ "$EUID" -eq 0 ]; then
    echo "Rode sem sudo: ./instalar.sh (a senha é pedida só quando precisar)." >&2
    exit 1
fi

porta=9600
if [ -f "$config" ]; then
    lida=$(sed -n 's/.*"porta"[^0-9]*\([0-9]\{1,5\}\).*/\1/p' "$config" | head -n 1)
    porta=${lida:-9600}
fi

fechar() {
    pkill -TERM -u "$UID" -f "^$pasta/controle-pc" || true
    for _ in 1 2 3 4 5 6; do
        pgrep -u "$UID" -f "^$pasta/controle-pc" > /dev/null || return 0
        sleep 0.5
    done
    pkill -KILL -u "$UID" -f "^$pasta/controle-pc" || true
}

if [ "${1:-}" = "--remover" ]; then
    fechar
    rm -rf "$pasta"
    rm -f "$atalho" "$icone" "$inicio"
    sudo rm -f "$regra" "$modulo"
    sudo udevadm control --reload
    if command -v ufw > /dev/null; then
        for rede in "${redes[@]}"; do
            sudo ufw delete allow proto tcp from "$rede" to any port "$porta" > /dev/null || true
        done
    fi
    echo "Controle PC removido. A senha e os controles continuam em $(dirname "$config")."
    exit 0
fi

echo "1/4 Copiando o programa para $pasta"
fechar
mkdir -p "$pasta"
install -m 755 controle-pc "$pasta/"
install -m 644 ./*.so "$pasta/"
install -Dm 644 icone.png "$icone"
mkdir -p "$(dirname "$atalho")"
cat > "$atalho" << FIM
[Desktop Entry]
Type=Application
Name=Controle PC
Comment=Controle este computador pelo celular
Exec="$pasta/controle-pc"
Icon=controle-pc
Categories=Utility;
StartupWMClass=controle-pc
FIM

echo "2/4 Liberando o mouse e o teclado virtuais (pede a sua senha)"
# "uaccess" dá acesso só a quem está usando o computador na tela, não a qualquer conta.
echo 'KERNEL=="uinput", SUBSYSTEM=="misc", TAG+="uaccess", OPTIONS+="static_node=uinput"' | sudo tee "$regra" > /dev/null
echo uinput | sudo tee "$modulo" > /dev/null
sudo modprobe uinput
sudo udevadm control --reload
sudo udevadm trigger --action=change --settle /sys/devices/virtual/misc/uinput

echo "3/4 Liberando a porta $porta no firewall, só para a rede local"
if command -v ufw > /dev/null; then
    for rede in "${redes[@]}"; do
        sudo ufw allow proto tcp from "$rede" to any port "$porta" comment 'Controle PC' > /dev/null
    done
elif systemctl is-active --quiet firewalld; then
    for rede in "${redes[@]}"; do
        regra_fw="rule family=ipv4 source address=$rede port port=$porta protocol=tcp accept"
        sudo firewall-cmd --quiet --add-rich-rule="$regra_fw"
        sudo firewall-cmd --quiet --permanent --add-rich-rule="$regra_fw"
    done
else
    echo "    Nenhum firewall conhecido encontrado; nada a liberar."
fi

echo "4/4 Ligando a descoberta automática (Avahi)"
if systemctl cat avahi-daemon.service > /dev/null 2>&1; then
    sudo systemctl enable --now --quiet avahi-daemon.service
else
    echo "    Avahi não instalado: no app, use o QR code ou o IP. Para ter a lista automática: sudo pacman -S avahi"
fi

echo
saida=$("$pasta/controle-pc" --testar 2>&1) || saida="$saida"$'\n'"FALHA o programa não abriu"
echo "$saida"
if grep -q "^FALHA" <<< "$saida"; then
    echo
    echo "Algo falhou acima. Reinicie o computador e rode ./instalar.sh de novo; se continuar, guarde esse texto."
else
    echo
    echo "Pronto. O Controle PC está no menu de aplicativos."
fi
setsid -f "$pasta/controle-pc" > /dev/null 2>&1 < /dev/null
