"use strict";
const $ = selector => document.querySelector(selector);
const search = $("#search");
const statusText = $("#status");
const help = $("#help");
const details = $("#package");
const versions = $("#versions");
const cards = [];
const info = {
  "com.rycia.avatardependencies": {
    platform: "Avatars",
    description: "An empty package that when installed, automatically installs common dependencies used by Rycia across avatar projects."
  },
  "com.rycia.worlddependencies": {
    platform: "Worlds",
    description: "An empty package that when installed, automatically installs common dependencies used by Rycia across world projects."
  },
  "com.rycia.minitools": {
    icon: "minitools", platform: "Avatars or Worlds",
    summary: "Lock selected shaders, copy hierarchy paths, armature transforms and blendshape weights, or optimize avatar textures.",
    menu: "Rycia → Objects · Rycia → Materials & Textures · Right-click → Rycia"
  },
  "com.rycia.toolbox": {
    icon: "toolbox", platform: "Windows",
    description: "Organize your VRChat asset collection to a massive, scalable degree, without being bounded to the confines of File Explorer. Packed with metadata, API, and translation providers.",
    menu: "Rycia → Toolbox"
  },
  "com.rycia.packageexporter": {
    icon: "export", platform: "No SDK required",
    description: "A rule-based package exporter. Makes up for the drawbacks of the default exporter, with the ability to pack packages in a format intended for easy, automatic installation.",
    menu: "Rycia → Package Exporter"
  }
};

$("#instructions").onclick = () => help.showModal();
for (const dialog of document.querySelectorAll("dialog")) {
  dialog.querySelector(".close").onclick = () => dialog.close();
  dialog.addEventListener("click", event => {
    const b = dialog.getBoundingClientRect();
    if (event.target === dialog && (event.clientX < b.left || event.clientX > b.right ||
        event.clientY < b.top || event.clientY > b.bottom)) dialog.close();
  });
}
for (const button of document.querySelectorAll("[data-copy]")) {
  let timer;
  const label = button.querySelector("span");
  const original = label.textContent;
  button.onclick = async () => {
    const input = document.getElementById(button.dataset.copy);
    try {
      await navigator.clipboard.writeText(input.value);
      label.textContent = "Copied!";
    } catch {
      if (!help.open) help.showModal();
      input.focus();
      input.select();
      label.textContent = "Press Ctrl+C";
    }
    clearTimeout(timer);
    timer = setTimeout(() => { label.textContent = original; }, 2500);
  };
}

// The repository publishes stable, numeric versions. Never order 1.10 behind 1.9.
function releases(pkg) {
  return Object.values(pkg.versions).filter(v => /^\d+\.\d+\.\d+$/.test(v.version))
    .sort((a,b) => b.version.localeCompare(a.version,"en",{numeric:true}));
}

function link(element, address) {
  element.hidden = true;
  element.removeAttribute("href");
  if (typeof address === "string" && address.startsWith("https://")) {
    element.href = address;
    element.hidden = false;
  }
}

function showPackage(list, extra) {
  versions.replaceChildren(...list.map((v,i) => new Option(
    (v.ryciaBuild ? "Build " + v.ryciaBuild + "  ·  VPM " : "v") + v.version + (i ? "" : "  ·  Latest"), i)));
  versions.onchange = () => {
    const item = list[versions.selectedIndex];
    $("#name").textContent = item.displayName;
    $("#identifier").textContent = item.name;
    $("#description").textContent = extra.description || item.description;
    $("#requirements").textContent = ["Unity " + item.unity + "+",extra.platform,extra.menu].filter(Boolean).join("   ·   ");
    $("#hash").textContent = item.zipSHA256 || "Unavailable";
    link($("#zip"),item.url);
    link($("#documentation"),item.documentationUrl);
    const repo = item.repository;
    link($("#source"),repo?.directory ? repo.url.replace(/\.git$/,"") + "/tree/main/" + repo.directory : repo?.url);
    const dl = details.querySelector("dl");
    dl.replaceChildren();
    for (const [name,rule] of Object.entries({...item.vpmDependencies,...item.dependencies})) {
      const term = document.createElement("dt");
      term.textContent = name;
      const value = document.createElement("dd");
      value.textContent = rule;
      dl.append(term,value);
    }
    dl.parentElement.hidden = !dl.childElementCount;
  };
  versions.onchange();
  for (const group of details.querySelectorAll("details")) group.open = false;
  details.showModal();
  details.scrollTop = 0;
}

function addPackage(list) {
  if (!list.length) return;
  const item = list[0];
  const extra = info[item.name] || {};
  const card = $("#card").content.firstElementChild.cloneNode(true);
  const icon = extra.icon || "cube";
  card.classList.add(icon);
  card.querySelector("use").setAttribute("href","#" + icon);
  card.querySelector("h3").textContent = item.displayName;
  card.querySelector("code").textContent = item.name;
  card.querySelector("p").textContent = extra.description || extra.summary || item.description;
  card.querySelector(".version").textContent = "v" + (item.ryciaBuild || item.version);
  card.querySelector(".unity").textContent = "Unity " + item.unity + "+";
  card.querySelector(".platform").textContent = extra.platform || "";
  link(card.querySelector(".guide"),item.documentationUrl);
  card.querySelector(".details").onclick = () => showPackage(list,extra);
  const text = [card.textContent,item.description,...(item.keywords || [])].join(" ").toLowerCase();
  cards.push({card,text});
  $("#packages").append(card);
}

function filter() {
  const tokens = search.value.trim().toLowerCase().split(/\s+/);
  let count = 0;
  for (const {card,text} of cards) {
    card.hidden = !tokens.every(t => text.includes(t));
    if (!card.hidden) count++;
  }
  $("#count").textContent = count;
  statusText.textContent = count ? "" : "No matching packages. Try another name or clear the search.";
}

async function load() {
  statusText.textContent = "Loading packages…";
  try {
    const response = await fetch("index.json",{cache:"no-cache"});
    if (!response.ok) throw new Error("Listing unavailable");
    const index = await response.json();
    for (const pkg of Object.values(index.packages)) addPackage(releases(pkg));
    if (!cards.length) throw new Error("No releases");
    search.disabled = false;
    search.oninput = filter;
    filter();
  } catch {
    statusText.textContent = "Couldn’t load the listing. ";
    const fallback = document.createElement("a");
    fallback.href = "https://github.com/Rycia/vpm#rycia";
    fallback.textContent = "View the packages on GitHub";
    statusText.append(fallback);
  }
}
load();
