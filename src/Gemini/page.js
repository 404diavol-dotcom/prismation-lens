// Runs inside the Gemini page: puts questions into the chat and tells the program what happens to them.
//
//   program -> page   open       a card has opened, the answers already on the page are not its own
//                     ask        question, text, image: fill the question field
//   page -> program   loaded     the page can take messages
//                     ready      hasImage, height: the user may send the question
//                     failed     reason: no-input, signed-out or no-text
//                     question   height: the field of a ready question has changed
//                     sent       the question has left
//                     answer     height, isWritten, titles: the answer has changed
//                     silent     Gemini did not answer
//                     pointer    position within the page, from 0 to 1
//
// card.css draws every stage by data-stage of the page and shows only the answers marked with data-on-card.
(() => {
  'use strict';

  const FIELD_WAIT_MS = 25000;
  const IMAGE_WAIT_MS = 3500;
  const IMAGE_ATTEMPTS = 3;
  const LONGEST_ANSWER_MS = 90000;
  const NO_TEXT_AFTER_END_MS = 8000;
  const LOOK_PAUSE_MS = 100;
  const SEND_REPEAT_MS = 700;
  const MOST_SEND_REPEATS = 60;

  const FIELD = '.ql-editor[contenteditable=true]';
  const FIELD_AREA = 'input-container';
  const REMOVE_IMAGE = "button:is([aria-label*='remove attachment' i], [aria-label*='remove file' i])";
  const SEND = "button[aria-label*='send message' i]";
  const STOP = "button[aria-label^='stop' i]";
  const UPLOADING = FIELD_AREA + ' [role=progressbar]';
  const ANSWER = "[id^='model-response-message-content']";
  const ANSWER_ROW = '.conversation-container';
  const TITLE = '.markdown :is(h1, h2, h3, h4)';

  if (window !== window.top || location.hostname !== 'gemini.google.com') {
    return;
  }

  const program = window.chrome.webview;
  const find = selector => document.querySelector(selector);
  const findAll = selector => [...document.querySelectorAll(selector)];
  const pause = ms => new Promise(done => setTimeout(done, ms));

  // idle -> preparing -> ready -> waiting -> answering
  let stage = 'idle';
  let waitingTimer;
  let question = 0;
  let sentAt = 0;
  let endedAt = 0;
  let isStopSeen = false;
  let lastReport = '';

  // Answers given before the current question, and those that belong to the open card.
  const oldAnswers = new Set();
  let cardAnswers = [];

  // ----- messages -----

  // Keep selection, scrolling and clicks in WebView2. Only the glass needs a copy.
  let moveFrame = 0;
  let lastMove;
  function sendPointer(event, pressed) {
    if (!question || !innerWidth || !innerHeight) return;
    program.postMessage({
      type: 'pointer', question, pressed,
      x: event.clientX / innerWidth, y: event.clientY / innerHeight
    });
  }

  const observe = { capture: true, passive: true };
  function cancelMove() {
    if (moveFrame) cancelAnimationFrame(moveFrame);
    moveFrame = 0;
    lastMove = null;
  }

  window.addEventListener('pointerout', event => {
    if (!event.relatedTarget) cancelMove();
  }, observe);
  window.addEventListener('pointermove', event => {
    if (!question) return;
    lastMove = event;
    if (moveFrame) return;
    moveFrame = requestAnimationFrame(() => {
      moveFrame = 0;
      sendPointer(lastMove, false);
      lastMove = null;
    });
  }, observe);
  window.addEventListener('pointerdown', event => {
    if (event.button !== 0) return;
    cancelMove();
    sendPointer(event, true);
  }, observe);

  function report(type, details) {
    const message = { type, question, ...details };
    const text = JSON.stringify(message);
    if (text !== lastReport) {
      lastReport = text;
      program.postMessage(message);
    }
  }

  program.addEventListener('message', ({ data }) => {
    if (data.type === 'open') {
      openCard();
    } else if (data.type === 'ask') {
      ask(data);
    }
  });

  function setStage(next) {
    clearInterval(waitingTimer);
    if (next === 'waiting') waitingTimer = setInterval(look, 1000);
    stage = next;
    document.documentElement.dataset.stage = stage;
  }

  function openCard() {
    cancelMove();
    question = 0;
    cardAnswers = [];
    findAll('[data-on-card]').forEach(x => delete x.dataset.onCard);
    setStage('idle');
  }

  // ----- preparing a question -----

  async function ask(request) {
    cancelMove();
    question = request.question;
    setStage('preparing');
    const isCurrent = () => question === request.question;

    const field = await waitFor(() => find(FIELD), FIELD_WAIT_MS);
    if (!isCurrent()) {
      return;
    }
    // Without signing in Gemini does not accept pictures.
    if (isSignedOut() || !field) {
      report('failed', { reason: isSignedOut() ? 'signed-out' : 'no-input' });
      return;
    }

    await buttonsAreCalm();
    const hasImage = await attachImage(toFile(request.image), isCurrent);
    if (!isCurrent()) {
      return;
    }
    replaceText(field, request.text);
    if (!hasText(field)) {
      report('failed', { reason: 'no-text' });
      return;
    }

    rememberOldAnswers();
    setStage('ready');
    report('ready', { hasImage, height: fieldHeight() });
  }

  function isSignedOut() {
    return findAll('a, button').some(x => (x.ariaLabel || x.textContent).trim().toLowerCase() === 'sign in');
  }

  // The field appears a little before the page can accept pictures.
  async function buttonsAreCalm() {
    let count = -1;
    while (count !== findAll('button').length) {
      count = findAll('button').length;
      await pause(150);
    }
  }

  function toFile(base64) {
    const bytes = Uint8Array.from(atob(base64), x => x.charCodeAt(0));
    return new File([bytes], 'screen.jpg', { type: 'image/jpeg' });
  }

  // An unsent question leaves its picture in the field, and there must be only one.
  async function attachImage(file, isCurrent) {
    findAll(REMOVE_IMAGE).forEach(x => x.click());
    await waitFor(() => !find(REMOVE_IMAGE), 1000);
    for (let attempt = 0; attempt < IMAGE_ATTEMPTS && isCurrent(); attempt++) {
      paste(file);
      if (await waitFor(() => find(REMOVE_IMAGE), IMAGE_WAIT_MS)) {
        return true;
      }
    }
    return false;
  }

  function paste(file) {
    const clipboardData = new DataTransfer();
    clipboardData.items.add(file);
    find(FIELD).dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true, cancelable: true }));
  }

  function replaceText(field, text) {
    field.focus();
    document.execCommand('selectAll');
    document.execCommand('insertText', false, text);
  }

  // ----- sending -----

  // Gemini ignores Enter while the picture is uploading, so the user's Enter is repeated until the question leaves.
  // Nothing is ever sent unless the user pressed Enter or clicked the button.
  async function sendForUser() {
    const sending = question;
    for (let i = 0; i < MOST_SEND_REPEATS; i++) {
      await pause(i === 0 ? 250 : SEND_REPEAT_MS);
      if (stage !== 'ready' || question !== sending) {
        return;
      }
      if (!find(UPLOADING)) {
        find(SEND)?.click();
      }
    }
  }

  window.addEventListener('keydown', event => {
    const isEnter = event.key === 'Enter' && !event.shiftKey && !event.repeat;
    if (isEnter && event.isTrusted && stage === 'ready') {
      sendForUser();
    }
  }, true);

  window.addEventListener('click', event => {
    if (event.isTrusted && stage === 'ready' && event.target.closest(SEND)) {
      sendForUser();
    }
  }, true);

  // ----- watching the question and its answer -----

  function look() {
    if (stage === 'ready') {
      watchQuestion();
    } else if (stage === 'waiting') {
      watchWaiting();
    } else if (stage === 'answering') {
      watchAnswer();
    }
  }

  function watchQuestion() {
    if (hasQuestionLeft()) {
      startWaiting();
      report('sent');
    } else {
      rememberOldAnswers();
      report('question', { height: fieldHeight() });
    }
  }

  function hasQuestionLeft() {
    return !find(REMOVE_IMAGE) && !hasText(find(FIELD));
  }

  function startWaiting() {
    sentAt = Date.now();
    endedAt = 0;
    isStopSeen = false;
    setStage('waiting');
  }

  function watchWaiting() {
    watchStopButton();
    const newest = findAll(ANSWER).pop();
    if (newest && !oldAnswers.has(newest.id) && hasText(newest)) {
      oldAnswers.add(newest.id);
      cardAnswers.push(newest.id);
      setStage('answering');
      watchAnswer();
    } else if (hasTakenTooLong()) {
      setStage('idle');
      report('silent');
    }
  }

  // "Stop" is shown exactly while the answer is being written.
  function watchStopButton() {
    const isWriting = find(STOP) !== null;
    if (isStopSeen && !isWriting && endedAt === 0) {
      endedAt = Date.now();
    }
    isStopSeen ||= isWriting;
  }

  function hasTakenTooLong() {
    return Date.now() - sentAt > LONGEST_ANSWER_MS
      || (endedAt > 0 && Date.now() - endedAt > NO_TEXT_AFTER_END_MS);
  }

  function watchAnswer() {
    watchStopButton();
    if (hasFollowUpQuestion()) {
      startWaiting();
      return;
    }
    const answers = cardAnswers.map(id => document.getElementById(id)).filter(x => x !== null);
    answers.forEach(x => x.closest(ANSWER_ROW).dataset.onCard = '');
    if (answers.length > 0) {
      report('answer', {
        height: answersHeight(answers),
        isWritten: endedAt > 0 || !isStopSeen,
        titles: answers.flatMap(titlesOf)
      });
    }
  }

  // The user has typed one more question right on the card.
  function hasFollowUpQuestion() {
    const lastRow = findAll(ANSWER_ROW).pop();
    return lastRow !== undefined && find(STOP) !== null
      && !lastRow.contains(document.getElementById(cardAnswers[cardAnswers.length - 1]));
  }

  function rememberOldAnswers() {
    findAll(ANSWER).forEach(x => oldAnswers.add(x.id));
  }

  // ----- measuring -----

  function fieldHeight() {
    return Math.ceil(find(FIELD_AREA).offsetHeight) + 12;
  }

  function answersHeight(answers) {
    const rows = answers.map(x => x.closest(ANSWER_ROW).getBoundingClientRect());
    return Math.ceil(rows[rows.length - 1].bottom - rows[0].top + find(FIELD_AREA).offsetHeight) + 8;
  }

  // Where every translation stands: the line from the word on the screen ends there.
  function titlesOf(answer) {
    return [...answer.querySelectorAll(TITLE)].map((title, index) => {
      const firstLine = linesOf(title)[0];
      return {
        answerId: answer.id,
        index,
        word: firstTextOf(title.nextElementSibling),
        y: firstLine ? firstLine.top + firstLine.height / 2 : -1
      };
    });
  }

  function linesOf(element) {
    const range = document.createRange();
    range.selectNodeContents(element);
    return range.getClientRects();
  }

  // The paragraph after a translation starts with the English word.
  function firstTextOf(element) {
    const texts = element ? document.createTreeWalker(element, NodeFilter.SHOW_TEXT) : null;
    while (texts && texts.nextNode()) {
      const text = texts.currentNode.data.trim();
      if (text !== '') {
        return text;
      }
    }
    return '';
  }

  // ----- helpers -----

  function hasText(element) {
    return element !== null && element.textContent.trim() !== '';
  }

  async function waitFor(check, longestMs) {
    const startedAt = Date.now();
    while (Date.now() - startedAt < longestMs) {
      const result = check();
      if (result) {
        return result;
      }
      await pause(30);
    }
    return null;
  }

  let isLookPlanned = false;

  function lookSoon() {
    if (!isLookPlanned) {
      isLookPlanned = true;
      setTimeout(() => {
        isLookPlanned = false;
        look();
      }, LOOK_PAUSE_MS);
    }
  }

  // The moment a question leaves is drawn at once, everything else can wait a little.
  function onPageChange() {
    if (stage === 'ready') {
      look();
    } else if (stage !== 'idle') {
      lookSoon();
    }
  }

  document.addEventListener('DOMContentLoaded', () => {
    setStage('idle');
    new MutationObserver(onPageChange).observe(document.body, {
      childList: true, subtree: true, characterData: true, attributeFilter: ['aria-label']
    });
    window.addEventListener('scroll', onPageChange, true);
    window.addEventListener('resize', onPageChange);
    report('loaded');
  });
})();
