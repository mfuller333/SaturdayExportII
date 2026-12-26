// Playback only. The C# exporter supplies all tool calls, decisions and recommendations.
(() => {
    "use strict";
    const el = id => document.getElementById(id);
    function node(tag, text, cls) {
        const result = document.createElement(tag);
        if (text) result.textContent = text;
        if (cls) result.className = cls;
        return result;
    }
    const lessons = {
        saturday: [
            "The export took 84 minutes. Blocking is the only approved lesson. Can it explain the delay?",
            "Four seconds of waiting won’t explain half an hour. Reads rose fifteenfold and the load finished after statistics maintenance. A DBA can approve a diagnostic replay on a test copy.",
            "Approve the check and rerun →", "approved"
        ],
        approved: [
            "You’ve approved Saturday’s diagnostic check in this simulation. Look at Memory when the same case runs again.",
            "The evidence stayed put. Memory gained a reviewed plan check, so the assistant can suggest a test replay. No production change was made.",
            "Investigate today →", "today"
        ],
        today: [
            "Another 84-minute run. Last Saturday’s plan check now scores 1.00. Does the evidence agree?",
            "Expand Locks and Memory. Memory stops at the direct blocker. Locks follows the same wait to 208. A perfect vector match just nominated the wrong suspect.",
            "Take away the evidence →", "unknown"
        ],
        unknown: [
            "The approved checks are still available. Remove the wait, reads, plan comparison and load order.",
            "A missing measurement is different from a normal one. Memory can rank the old lessons but cannot certify either diagnosis.",
            "Try conflicting signals →", "both"
        ],
        both: [
            "Bring back Saturday’s plan change and today’s blocking. What deserves the first call?",
            "Both signals matter. Check the blocking chain first, then measure again. Extra reads alone cannot put a timestamp on those missing minutes.",
            "Test the five-minute rule →", "below"
        ],
        below: [
            "Today’s wait is now 299 seconds. Keep the plan, reads and direct blocker unchanged.",
            "The rule requires at least 300 seconds. This wait is real, but it falls just below the lab’s cutoff. Try adding one second.",
            "Add one second →", "threshold"
        ],
        threshold: [
            "Same case, now with a 300-second wait. Watch which follow-up calls Locks makes.",
            "Five minutes meets my threshold. SQL Server didn’t develop a new opinion in that second. You just found one of mine.",
            "Delay Locks →", "slowLocks"
        ],
        slowLocks: [
            "Return to the 18-minute wait. Hold the Locks agent past the shared two-second deadline.",
            "Memory has a lead. The dedicated Locks check missed the deadline, so the coordinator asks for evidence. Late findings stay out.",
            "Delay Memory instead →", "slowMemory"
        ],
        slowMemory: [
            "Let Locks finish in time. Hold the Memory agent past the same two-second deadline.",
            "The lock chain stands on its own. The assistant can still prioritize blocking, but it cannot offer a playbook from the missing lookup.",
            "Compare with today →", "today"
        ]
    };
    const verdicts = {
        plan: "Review the plan and load order",
        blocking: "Investigate blocking first",
        "insufficient evidence": "Collect more evidence"
    };
    const ui = el("scenario");
    let cases, current, rows, limit, tick, timer;
    function buildRow(agent, index) {
        const item = node("details", "", "track");
        const summary = node("summary");
        const label = node("span", "0" + (index + 1) + "  " + agent.name, "agent");
        const rail = node("span", "", "rail");
        rail.setAttribute("aria-hidden", "true");
        const cells = Array.from({length: 6}, () => node("i"));
        rail.append(...cells);
        const fact = node("span", "", "fact");
        const calls = node("span", "", "calls");
        summary.append(label, rail, fact, calls);
        const trace = node("div", "", "trace");
        const list = node("ol");
        const steps = agent.steps.map(step => {
            const line = node("li");
            line.append(node("code", step.tool), node("span", step.reason), node("p", step.observation));
            list.append(line);
            return line;
        });
        const stop = node("p", agent.stop, "stop");
        trace.append(node("p", agent.goal), list, stop);
        item.append(summary, trace);
        el("tracks").append(item);
        return () => {
            const read = Math.min(tick, steps.length);
            const done = steps.length ? read === steps.length : tick === limit;
            const state = done ? (steps.length ? "done" : "missed") : tick ? "running" : "";
            item.className = "track " + state;
            steps.forEach((line, i) => line.hidden = i >= read);
            cells.forEach((cell, i) => cell.classList.toggle("lit", i < read));
            calls.textContent = state === "missed" ? "Timeout" : read + "/6";
            fact.textContent = done ? agent.detail : !tick ? agent.goal :
                read ? agent.steps[read - 1].tool : "Waiting for a response…";
            stop.hidden = !done;
        };
    }
    function pause() {
        clearInterval(timer);
        timer = null;
    }
    function display() {
        const finished = tick === limit;
        if (finished) pause();
        rows.forEach(refresh => refresh());
        el("play").textContent = timer ? "Ⅱ  Pause" : finished ? "↻  Replay" :
            tick ? "▶  Resume" : "▶  Run investigation";
        el("step").disabled = el("finish").disabled = finished;
        el("status").textContent = finished ? "Evidence ready · Choose a lead below" :
            tick ? (timer ? "Reading" : "Paused") + " · Round " + tick + " of " + limit :
            "Up to six reads per agent · Shared 2 s deadline";
        el("decision").hidden = !finished;
    }
    function nextRead() {
        tick = Math.min(limit, tick + 1);
        display();
    }
    function play() {
        if (timer) {
            pause();
            display();
            return;
        }
        if (tick === limit) resetRun();
        timer = setInterval(nextRead, 1150);
        nextRead();
    }
    function pick(button, choice) {
        for (const option of el("choices").children)
            option.setAttribute("aria-pressed", String(option === button));
        const correct = current.choice === choice;
        el("tip").textContent = correct ? "You and the assistant agree." :
            "The assistant took another route. Compare its decision with your pick.";
        el("verdict").textContent = verdicts[current.choice];
        el("advice").textContent = current.advice;
        el("lesson").textContent = lessons[ui.value][1];
        el("next").textContent = lessons[ui.value][2];
        el("interval").hidden = !["today", "both", "slowMemory"].includes(ui.value);
        el("report").hidden = false;
        el("status").textContent = "Report ready";
        el("report").focus({preventScroll:true});
        el("decision").scrollIntoView({block:"start"});
    }
    function resetRun() {
        pause();
        tick = 0;
        el("report").hidden = true;
        el("tip").textContent = "";
        el("tracks").replaceChildren();
        rows = current.agents.map(buildRow);
        limit = Math.max(...current.agents.map(a => a.steps.length));
        el("choices").replaceChildren();
        for (const [choice, label] of Object.entries(verdicts)) {
            const button = node("button", label);
            button.addEventListener("click", () => pick(button, choice));
            el("choices").append(button);
        }
        display();
    }
    function select(key, autoplay) {
        ui.value = key;
        current = cases[key];
        el("case").textContent = ui.selectedOptions[0].textContent;
        el("brief").textContent = lessons[key][0];
        resetRun();
        if (autoplay) {
            el("case").focus({preventScroll:true});
            el("lab").scrollIntoView({block:"start"});
            play();
        }
    }
    // The poster remains available even if the visitor prefers no motion.
    const cover = el("cover");
    let animate = matchMedia("(prefers-reduced-motion: no-preference)").matches;
    function setCover() {
        el("motion").media = animate ? "all" : "not all";
        cover.textContent = animate ? "Pause cover" : "Animate cover";
        cover.hidden = false;
    }
    setCover();
    cover.onclick = () => { animate = !animate; setCover(); };
    function openBudget() {
        if (location.hash === "#budget") el("budget").open = true;
    }
    openBudget();
    addEventListener("hashchange", openBudget);
    document.querySelector('a[href="#budget"]').onclick = () => { el("budget").open = true; };

    async function init() {
        const response = await fetch("cases.json", {credentials:"omit"});
        if (!response.ok) throw Error("Missing replay data");
        cases = await response.json();
        for (const key of Object.keys(lessons)) {
            const c = cases[key];
            if (!c || !Object.hasOwn(verdicts, c.choice) || c.agents.length !== 5 ||
                c.agents.some(a => a.steps.length > 6)) throw Error("Invalid replay data");
        }
        ui.onchange = () => select(ui.value, true);
        el("start").onclick = () => select(ui.value, true);
        el("play").onclick = play;
        el("finish").onclick = () => { tick = limit; display(); };
        el("step").onclick = () => { pause(); nextRead(); };
        el("next").onclick = () => select(lessons[ui.value][3], true);
        el("reset").onclick = () => { select("saturday", false); el("case").focus(); };
        for (const item of document.querySelectorAll("[data-test]"))
            item.onclick = () => select(item.dataset.test, true);
        select("saturday", false);
        ui.disabled = el("play").disabled = el("start").disabled = false;
    }
    init().catch(() => {
        el("status").textContent = "The recorded cases didn’t load. Reload or ";
        const fallback = node("a", "follow the text walkthrough");
        fallback.href = "https://github.com/mfuller333/SaturdayExportII/blob/HEAD/lab/README.md";
        el("status").append(fallback);
    });
})();
